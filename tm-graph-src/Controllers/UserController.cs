using System.ComponentModel.DataAnnotations;
using System.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using tm_graph.Types;
using tm_graph_src.Binders;
using tm_graph_src.Exceptions;
using tm_graph_src.Http;
using tm_graph_src.Options;
using tm_graph_src.Services;

namespace tm_graph_src.Controllers;

[Authorize]
[Route("api/[controller]")]
[ApiController]
public class UserController(
    AppDbContext appDbContext,
    UniquenessVerifierService uniquenessVerifierService,
    EmailVerificationService emailVerificationService,
    IOptions<EmailVerificationCodeOptions> emailCodeOptions,
    StatefulHashService statefulHashService) : ControllerBase
{
    private const string VerificationCookiePath = "/api/user";

    [HttpGet("me")]
    public IActionResult GetUser([CurrentUser] User user) =>
        Ok(new PublicUserDto(user.Id, user.Username, user.Email!));

    [HttpPost("username")]
    public async Task<IActionResult> ChangeUsername(
        [FromBody]
        [RegularExpression(RegularExpressions.UsernameRegex, ErrorMessage = "Invalid username")]
        string username,
        [CurrentUser(TrackingMode.Track)] User user)
    {
        await using var transaction = await appDbContext.Database.BeginTransactionAsync();
        await uniquenessVerifierService.UserNameUnique(username);
        user.Username = username;
        await appDbContext.SaveChangesAsync();
        await transaction.CommitAsync();
        return Ok(new PublicUserDto(user.Id, user.Username, user.Email!));
    }

    [HttpPost("email")]
    public async Task<IActionResult> RequestEmailChange([CurrentUser] User user, [FromBody] ChangeEmailDto emailDto)
    {
        var email = emailDto.Normalize().NewEmail;
        return await BeginVerification(
            user,
            email,
            EmailVerificationReason.EmailChange,
            () => uniquenessVerifierService.EmailUnique(email));
    }

    [HttpPost("email/confirm")]
    public async Task<IActionResult> ConfirmEmailChange(
        [CurrentUser(TrackingMode.Track)] User user,
        [FromBody] VerificationCodeDto codeDto)
    {
        await using var transaction = await appDbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        var attempt = await CompleteVerification(user, codeDto.Code, EmailVerificationReason.EmailChange);
        user.Email = attempt.PendingEmail;
        await appDbContext.SaveChangesAsync();
        await transaction.CommitAsync();
        return Ok(new PublicUserDto(user.Id, user.Username, user.Email!));
    }

    [HttpPost("password")]
    public async Task<IActionResult> RequestPasswordChange([CurrentUser] User user)
    {
        var email = user.Email ?? throw new BadRequestException("Email is not confirmed");
        return await BeginVerification(user, email, EmailVerificationReason.PasswordReset);
    }

    [HttpPost("password/confirm")]
    public async Task<IActionResult> ConfirmPasswordChange(
        [CurrentUser(TrackingMode.Track)] User user,
        [FromBody] ChangePasswordDto passwordDto)
    {
        await using var transaction = await appDbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        await CompleteVerification(user, passwordDto.Code, EmailVerificationReason.PasswordReset);
        user.Hash = statefulHashService.Hash(passwordDto.Password);
        await appDbContext.SaveChangesAsync();
        await transaction.CommitAsync();
        return NoContent();
    }
    
    private async Task<IActionResult> BeginVerification(
        User user,
        string email,
        EmailVerificationReason reason,
        Func<Task>? ensureAvailable = null)
    {
        await using var transaction = await appDbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        if (ensureAvailable is not null) await ensureAvailable();
        var result = await emailVerificationService.Initiate(user.Id, email, reason);
        if (result is not Success<VerificationCredentials> success)
            throw new ConflictException("Verification is already in progress");
        await transaction.CommitAsync();
        Response.Cookies.Append(
            VerificationCookies.Name(reason),
            success.Payload.Token,
            VerificationCookies.Options(emailCodeOptions.Value.TtlSeconds, VerificationCookiePath));
        return Ok();
    }
    
    private async Task<VerificationAttempt> CompleteVerification(
        User user,
        string code,
        EmailVerificationReason reason)
    {
        var token = Request.Cookies[VerificationCookies.Name(reason)]
                    ?? throw new UnauthorizedException("No verification token");
        var result = await emailVerificationService.Complete(
            new VerificationCredentials(token, code),
            reason,
            user.Id);
        if (result is not VerificationAttempt attempt)
            throw new BadRequestException("Invalid or expired verification code");
        VerificationCookies.Delete(Response, reason, VerificationCookiePath);
        return attempt;
    }
}

public record ChangeEmailDto(
    [Required]
    [EmailAddress]
    [MaxLength(64)]
    string NewEmail)
{
    public ChangeEmailDto Normalize() => this with { NewEmail = NewEmail.Trim().ToLowerInvariant() };
}

public record VerificationCodeDto(
    [Required]
    [RegularExpression(RegularExpressions.VerificationCodeRegex, ErrorMessage = "Invalid code")]
    string Code);

public record ChangePasswordDto(
    [Required]
    [RegularExpression(RegularExpressions.VerificationCodeRegex, ErrorMessage = "Invalid code")]
    string Code,
    [MaxLength(64)]
    [MinLength(8)]
    string Password);
