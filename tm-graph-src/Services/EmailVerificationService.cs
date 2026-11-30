using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using tm_graph.Types;
using tm_graph_src.Exceptions;
using tm_graph_src.Options;
using NotImplementedException = System.NotImplementedException;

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

    public async Task<bool> IsBeingVerified(string email, string? exceptUserId = null)
    {
        var va = await appDbContext.VerificationAttempts.FirstOrDefaultAsync(attempt =>
            attempt.PendingEmail == email
            && attempt.Status == VerificationStatus.Pending
            && (exceptUserId == null || attempt.UserId != exceptUserId));
        if (va is null) return false;
        if (IsInProcess(va)) return true;
        va.Status = VerificationStatus.Failed;
        await appDbContext.SaveChangesAsync();
        return false;
    }

    /// <summary>
    /// Starts a new verification attempt and sends the code to the target email.
    /// </summary>
    /// <exception cref="ConflictException">The email is already claimed by another active attempt.</exception>
    public async Task<InitiateResult> Initiate(string userId, string email, EmailVerificationReason reason)
    {
        var lastAttempt = appDbContext.VerificationAttempts.FirstOrDefault(va => va.Status == VerificationStatus.Pending && va.PendingEmail == email);

        if (IsInProcess(lastAttempt)) return new VerificationInProcess(lastAttempt!);
        if (IsOutdated(lastAttempt)) lastAttempt!.Status = VerificationStatus.Failed;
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
        await emailSender.SendEmailAsync(email, 
            _options.EmailSubject, 
            _options.EmailBodyTemplate
                .Replace("{code}", credentials.Code)
                .Replace("{reason}", reason.ToString()));
        return new Success<VerificationCredentials>(credentials);
    }

    private static bool IsInProcess(VerificationAttempt? la) => la is not null && la.ExpiresAt > DateTime.UtcNow;

    private static bool IsOutdated(VerificationAttempt? la) => la is not null && la.ExpiresAt <= DateTime.UtcNow;

    /// <summary>
    /// Completes the attempt identified by the session token. On success the pending email is returned and the attempt is marked as successful.
    /// </summary>
    /// <param name="userId">When set, only an attempt belonging to this user can be completed.</param>
    public async Task<VerificationResults> Complete(VerificationCredentials credentials, EmailVerificationReason reason, string? userId = null)
    {
        var tokenHash = statelessHashService.Hash(credentials.Token);
        var codeHash = statelessHashService.Hash(credentials.Code);
        var attempt = await appDbContext.VerificationAttempts
            .FirstOrDefaultAsync(candidate 
                => (candidate.CodeHash == codeHash && candidate.TokenHash == tokenHash) 
                   && candidate.Status == VerificationStatus.Pending
                   && candidate.Reason == reason
                   && candidate.ExpiresAt > DateTime.UtcNow
                   && (userId == null || candidate.UserId == userId));
        if (attempt is null)
            return new NoActiveAttempt();
        attempt.Status = VerificationStatus.Succeeded;
        await appDbContext.SaveChangesAsync();
        return attempt;
    }
}
