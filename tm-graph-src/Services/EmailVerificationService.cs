using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using tm_graph_src.Exceptions;
using tm_graph_src.Options;
using tm_graph.Types;

namespace tm_graph_src.Services;


public class EmailVerificationService(
    IEmailSender emailSender,  
    AppDbContext appDbContext,
    IOptions<EmailVerificationCodeOptions> options, 
    IStatelessHashService statelessHashService
    )

{

    public async Task<bool> IsBeingVerified(string email)
    {
        return await appDbContext.VerificationAttempts.AnyAsync(va =>
            va.PendingEmail == email && va.Result == false && va.ExpiresAt > DateTimeOffset.UtcNow);
    }

    private async Task<VerificationAttempt?> _getActiveAttempt(string userId, EmailVerificationReason reason)
    {
        return await appDbContext.VerificationAttempts.FirstOrDefaultAsync(va =>
            va.Result == false && va.UserId == userId && va.ExpiresAt > DateTimeOffset.UtcNow && va.Reason == reason);
    }
    
    
    
    public async Task<InitiateResult> Initiate(string userId, string email, EmailVerificationReason reason)
    {
        if (await _getActiveAttempt(userId, reason) is { } activeAttempt)
            return new VerificationInProcess(activeAttempt);
        if (await IsBeingVerified(email)) throw new BadRequestException("Email is already claimed");
        var credentials = new VerificationCredentials
        (
            RandomNumberGenerator.GetString(CryptoConsts.Alphanumeric, CryptoConsts.TokenLength), 
            RandomNumberGenerator.GetString(CryptoConsts.Digits, CryptoConsts.CodeLength)
        );
        var (tokenHash, codeHash) = (statelessHashService.Hash(credentials.Token), statelessHashService.Hash(credentials.Code));
        var va = new VerificationAttempt()
        {
            TokenHash = tokenHash,
            CodeHash = codeHash,
            ExpiresAt = DateTimeOffset.UtcNow.AddSeconds(options.Value.TtlSeconds),
            PendingEmail = email,
            UserId = userId
        };

        await emailSender.SendEmailAsync(
                email,
                options.Value.EmailSubject, options.Value.EmailBodyTemplate.Replace("{code}", credentials.Code).Replace("{reason}", reason.ToString()));
        await appDbContext.AddAsync(va);
        await appDbContext.SaveChangesAsync();
        return new Success<VerificationCredentials>(credentials);
    }
    
    
    public async Task<VerificationResults> Complete(string userId, VerificationCredentials credentials, EmailVerificationReason reason)
    {
        var attempt = await _getActiveAttempt(userId, reason);
        if (attempt is null) return new NoActiveAttempt();
        var codeMatches = statelessHashService.Verify(credentials.Code, attempt.CodeHash);
        var tokenMatches = statelessHashService.Verify(credentials.Token, attempt.TokenHash);
        
        switch ((codeMatches, tokenMatches))
        {
            case (true, true):
                attempt.Result = true;
                await appDbContext.SaveChangesAsync();
                return new Success<string>(attempt.PendingEmail);
            case (false, true):
                return new Fail(VerificationFailReason.WrongCode);
            case (true, false):
                return new Fail(VerificationFailReason.WrongToken);
            case (false, false):
                return new Fail(VerificationFailReason.WrongCredentials);
        }
    }
    
    public async Task<InitiateResult> Initiate(User user, EmailVerificationReason reason) => await Initiate(user.Id, user.Email, reason);

    public async Task<VerificationResults> Complete(User user, VerificationCredentials credentials,
        EmailVerificationReason reason) => await Complete(user.Id, credentials, reason);

}
