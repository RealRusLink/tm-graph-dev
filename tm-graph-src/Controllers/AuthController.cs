using System.ComponentModel.DataAnnotations;
using System.Data;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using tm_graph_src.Exceptions;
using tm_graph_src.Extensions;
using tm_graph_src.Options;
using tm_graph_src.Services;
using tm_graph.Types;
using Microsoft.EntityFrameworkCore;
using static System.Text.RegularExpressions.Regex;

namespace tm_graph_src.Controllers;

[ApiController]
[Route("api/[controller]")]
public class AuthController(AppDbContext appDbContext, EmailVerificationService emailVerificationService, UniquenessVerifierService uniquenessVerifierService, StatefulHashService statefulHashService, IOptions<EmailVerificationCodeOptions> options) : ControllerBase
{
    public const string RegisterCookieName = "X-Register-Verification-Token";

    private const string ConfirmPath = "/api/auth/confirm";
    private const string LoginErrorMessage = "Wrong identifier or password";
    private const string UnverifiedEmailMessage = "Your email adress is not verified yet";

    [HttpPost("register")]
    public async Task<IActionResult> Register([FromBody] CreateUserDto userDto)
    {
        userDto = userDto.Normalize();
        var user = new User
        {
            Username = userDto.Username,
            Email = null,
            Hash = statefulHashService.Hash(userDto.Password)
        };
        await using var transaction = await appDbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        await uniquenessVerifierService.UserUnique(userDto);
        appDbContext.Users.Add(user);
        await appDbContext.SaveChangesAsync();
        var initiateResult = await emailVerificationService.Initiate(user.Id, userDto.Email, EmailVerificationReason.Registration);
        if (initiateResult is not Success<VerificationCredentials> success)
            throw new ConflictException("Verification is already in progress");
        var session = success.Payload.Token;
        await transaction.CommitAsync();
        Response.Cookies.Append(RegisterCookieName, session, new CookieOptions()
        {
            Expires = DateTimeOffset.UtcNow.AddSeconds(options.Value.TtlSeconds),
            HttpOnly = true,
            Secure = true,
            SameSite = SameSiteMode.Strict,
            Path = ConfirmPath
        });
        return Accepted();
    }

    [HttpPost("register/confirm")]
    public async Task<IActionResult> Confirm([FromBody] ConfirmDto confirmDto)
    {
        var session = Request.Cookies[RegisterCookieName] ?? "";
        await using var transaction = await appDbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead);
        var result = await emailVerificationService.Complete(
            new VerificationCredentials(session, confirmDto.Code),
            EmailVerificationReason.Registration);
        if (result is not VerificationAttempt attempt) throw new BadRequestException();
        var user = await appDbContext.Users.FirstAsync(u => u.Id == attempt.UserId);
        user.Email = attempt.PendingEmail;
        await appDbContext.SaveChangesAsync();
        await HttpContext.UserSignIn(user, confirmDto.RememberMe);
        Response.Cookies.Delete(RegisterCookieName);
        await transaction.CommitAsync();
        return Ok(new PublicUserDto(user.Id, user.Username, user.Email));
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login([FromBody] LoginDto loginDto)
    {
        var identifier = loginDto.Identifier.Trim();
        User? user;
        if (IsMatch(identifier, RegularExpressions.EmailRegex))
        {
            user = await appDbContext.Users.FirstOrDefaultAsync((u) => u.Email == identifier.ToLowerInvariant());
        }
        else if (IsMatch(identifier, RegularExpressions.UsernameRegex))
        {
            user = await appDbContext.Users.FirstOrDefaultAsync((u) => u.Username == identifier);
        }
        else
        {
            throw new BadRequestException("Invalid identifier");
        }
        var hash = user?.Hash ?? statefulHashService.DummyHash;
        var passwordMatches = statefulHashService.Verify(hash, loginDto.Password);
        if (user is null || !passwordMatches) throw new BadRequestException(LoginErrorMessage);
        if (user.Email is null) throw new BadRequestException(UnverifiedEmailMessage);
        await HttpContext.UserSignIn(user, loginDto.RememberMe);
        return Ok(new PublicUserDto(user.Id, user.Username, user.Email!));
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.UserSignOut();
        return NoContent();
    }
}

public record CreateUserDto(
    [MaxLength(24)]
    [MinLength(3)]
    [RegularExpression(@"^[a-zA-Z0-9_]+$", ErrorMessage = "Invalid username")]
    string Username,

    [MaxLength(64)]
    [MinLength(8)]
    [EmailAddress]
    string Email,

    [MaxLength(64)] [MinLength(8)] string Password

)
{
    public CreateUserDto Normalize()
    {
        return this with
        {
            Username = Username.Trim(), 
            Email = Email.Trim().ToLowerInvariant()
        };
    }
};

public record LoginDto(
    [MaxLength(64)]
    [MinLength(3)]
    string Identifier,
    [MaxLength(64)]
    [MinLength(8)]
    string Password,
    [property: JsonPropertyName("remember_me")]
    bool RememberMe = false
);

public record ConfirmDto(
    [Required]
    [RegularExpression(@"^[0-9]{12}$", ErrorMessage = "Invalid code")]
    string Code,
    [property: JsonPropertyName("remember_me")]
    bool RememberMe = false
);

public record PublicUserDto(
    string Id,
    string Username,
    string Email
    );
