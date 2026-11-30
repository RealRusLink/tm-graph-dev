using tm_graph.Types;

namespace tm_graph_src.Http;

public static class VerificationCookies
{
    public const string Template = "X-Verification-Token";

    public const string RegistrationName = Template + "-Registration";

    public static string Name(EmailVerificationReason reason) => $"{Template}-{reason}";

    public static CookieOptions Options(int ttlSeconds, string path) => new()
    {
        Expires = DateTimeOffset.UtcNow.AddSeconds(ttlSeconds),
        MaxAge = TimeSpan.FromSeconds(ttlSeconds),
        HttpOnly = true,
        Secure = true,
        SameSite = SameSiteMode.Strict,
        Path = path
    };

    public static void Delete(HttpResponse response, EmailVerificationReason reason, string path) =>
        response.Cookies.Delete(Name(reason), new CookieOptions
        {
            Path = path,
            Secure = true,
            SameSite = SameSiteMode.Strict
        });
}
