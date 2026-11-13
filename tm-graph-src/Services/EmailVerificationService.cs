using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using tm_graph.Types;
using tm_graph_src.Exceptions;
using tm_graph_src.Options;

namespace tm_graph_src.Services;

/// <summary>
/// Read-only view over verification attempts, used to keep the pending email state inside this service.
/// </summary>
public interface IPendingEmailQuery
{
    Task<bool> IsBeingVerified(string email, string? exceptUserId = null);
}

public class EmailVerificationService(
    IEmailSender emailSender,
    AppDbContext appDbContext,
    IOptions<EmailVerificationCodeOptions> options,
    IStatelessHashService statelessHashService) : IPendingEmailQuery
{
    private readonly EmailVerificationCodeOptions _options = options.Value;

    private Task<VerificationAttempt?> GetActiveAttempt(string userId, EmailVerificationReason reason)
    {
        var now = DateTime.UtcNow;
        return appDbContext.VerificationAttempts.FirstOrDefaultAsync(attempt =>
            !attempt.Result
            && attempt.UserId == userId
            && attempt.Reason == reason
            && attempt.ExpiresAt > now);
    }

    public Task<bool> IsBeingVerified(string email, string? exceptUserId = null)
    {
        var now = DateTime.UtcNow;
        return appDbContext.VerificationAttempts.AnyAsync(attempt =>
            attempt.PendingEmail == email
            && !attempt.Result
            && attempt.ExpiresAt > now
            && (exceptUserId == null || attempt.UserId != exceptUserId));
    }

    /// <summary>
    /// Starts a new verification attempt and sends the code to the target email.
    /// </summary>
    /// <exception cref="ConflictException">The email is already claimed by another active attempt.</exception>
    public async Task<InitiateResult> Initiate(string userId, string email, EmailVerificationReason reason)
    {
        if (await GetActiveAttempt(userId, reason) is { } activeAttempt)
            return new VerificationInProcess(activeAttempt);

        if (await IsBeingVerified(email, userId))
            throw new ConflictException("Email is already being verified");

        var credentials = new VerificationCredentials(
            RandomNumberGenerator.GetString(CryptoConsts.Alphanumeric, CryptoConsts.TokenLength),
            RandomNumberGenerator.GetString(CryptoConsts.Digits, CryptoConsts.CodeLength));

        var attempt = new VerificationAttempt
        {
            UserId = userId,
            PendingEmail = email,
            Reason = reason,
            TokenHash = statelessHashService.Hash(credentials.Token),
            CodeHash = statelessHashService.Hash(credentials.Code),
            ExpiresAt = DateTime.UtcNow.AddSeconds(_options.TtlSeconds)
        };

        appDbContext.VerificationAttempts.Add(attempt);
        await appDbContext.SaveChangesAsync();

        try
        {
            await emailSender.SendEmailAsync(
                email,
                _options.EmailSubject,
                _options.EmailBodyTemplate
                    .Replace("{code}", credentials.Code)
                    .Replace("{reason}", reason.ToString()));
        }
        catch
        {
            appDbContext.VerificationAttempts.Remove(attempt);
            await appDbContext.SaveChangesAsync();
            throw;
        }

        return new Success<VerificationCredentials>(credentials);
    }

    /// <summary>
    /// Completes the attempt identified by the session token. On success the user email is set to the pending one
    /// and the attempt is marked as successful in the same save.
    /// </summary>
    public async Task<VerificationResults> Complete(string token, string code, EmailVerificationReason reason)
    {
        var tokenHash = statelessHashService.Hash(token);
        var now = DateTime.UtcNow;
        var attempt = await appDbContext.VerificationAttempts
            .Include(candidate => candidate.User)
            .FirstOrDefaultAsync(candidate =>
                candidate.TokenHash == tokenHash
                && !candidate.Result
                && candidate.Reason == reason
                && candidate.ExpiresAt > now);

        if (attempt is null)
            return new NoActiveAttempt();

        if (!statelessHashService.Verify(code, attempt.CodeHash))
            return new Fail(VerificationFailReason.WrongCode);

        var user = attempt.User;
        user.Email = attempt.PendingEmail;
        attempt.Result = true;
        await appDbContext.SaveChangesAsync();

        return new Success<User>(user);
    }
}
