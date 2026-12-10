using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using tm_graph_src;
using tm_graph_src.Controllers;
using tm_graph_src.Services;

namespace tm_graph_tests;

public class AuthEndpointsTest : IAsyncLifetime
{
    private const string Password = "password123";

    private readonly AppApiFactory _factory = new();
    private HttpClient _client = null!;

    public async Task InitializeAsync()
    {
        await _factory.InitializeAsync();
        _client = CreateClient(_factory);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
    }

    private static HttpClient CreateClient(AppApiFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = true
        });

    private Task<HttpResponseMessage> RegisterAsync(
        string username = "newuser",
        string email = "new@example.com",
        string password = Password) =>
        _client.PostAsJsonAsync("/api/auth/register", new RegisterRequest(username, email, password));

    private Task<HttpResponseMessage> ConfirmAsync(string code, bool rememberMe = false) =>
        _client.PostAsJsonAsync("/api/auth/register/confirm", new ConfirmRequest(code, rememberMe));

    private Task<HttpResponseMessage> LoginAsync(
        string identifier,
        string password = Password,
        bool rememberMe = false) =>
        _client.PostAsJsonAsync("/api/auth/login", new LoginRequest(identifier, password, rememberMe));

    private async Task<PublicUserDto> RegisterAndConfirmAsync(
        string username = "newuser",
        string email = "new@example.com",
        bool rememberMe = false)
    {
        var register = await RegisterAsync(username, email);
        Assert.Equal(HttpStatusCode.Accepted, register.StatusCode);

        var confirm = await ConfirmAsync(TestServices.ExtractCode(_factory.Email), rememberMe);
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);

        return await ReadUserAsync(confirm);
    }

    private static async Task<PublicUserDto> ReadUserAsync(HttpResponseMessage response)
    {
        var user = await response.Content.ReadFromJsonAsync<PublicUserDto>();
        Assert.NotNull(user);
        return user;
    }

    private static string GetCookieValue(HttpResponseMessage response, string cookieName)
    {
        var setCookie = response.Headers.GetValues("Set-Cookie")
            .Single(c => c.StartsWith($"{cookieName}=", StringComparison.Ordinal));
        return setCookie.Split(';')[0][(cookieName.Length + 1)..];
    }

    private IServiceScope CreateScope() => _factory.Services.CreateScope();

    [SkippableFact]
    public async Task Register_ShouldReturnAcceptedAndSendCode()
    {
        var response = await RegisterAsync();

        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

        var message = Assert.Single(_factory.Email.Messages);
        Assert.Equal("new@example.com", message.To);
        Assert.Contains("Your code is", message.Text);

        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie"));
        Assert.Contains($"{AuthController.RegisterCookieName}=", cookie);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/api/auth/register/confirm", cookie, StringComparison.OrdinalIgnoreCase);

        using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var pending = await db.Users.SingleAsync();
        Assert.Equal("newuser", pending.Username);
        Assert.Null(pending.Email);
    }

    [SkippableFact]
    public async Task Register_ShouldNormalizeEmail()
    {
        await RegisterAsync(email: "New@Example.COM");

        var message = Assert.Single(_factory.Email.Messages);
        Assert.Equal("new@example.com", message.To);

        await ConfirmAsync(TestServices.ExtractCode(_factory.Email));

        using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stored = await db.Users.SingleAsync();
        Assert.Equal("new@example.com", stored.Email);
    }

    [SkippableFact]
    public async Task Confirm_ShouldCreateUserAndSession()
    {
        var response = await RegisterAsync();
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);

        var code = TestServices.ExtractCode(_factory.Email);
        var confirm = await ConfirmAsync(code);
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);

        var dto = await ReadUserAsync(confirm);
        Assert.NotEqual(string.Empty, dto.Id);
        Assert.Equal("newuser", dto.Username);
        Assert.Equal("new@example.com", dto.Email);

        var cookies = confirm.Headers.GetValues("Set-Cookie");
        Assert.Contains(cookies, c =>
            c.StartsWith($"{SessionAuthenticationHandler.SessionCookieName}=", StringComparison.Ordinal));
        Assert.Contains(cookies, c =>
            c.StartsWith($"{AuthController.RegisterCookieName}=", StringComparison.Ordinal));

        using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await db.Users.SingleAsync();
        var session = await db.Sessions.SingleAsync();

        Assert.Equal(dto.Id, user.Id);
        Assert.Equal(user.Id, session.UserId);
        Assert.True(new StatefulHashService().Verify(user.Hash, Password));
        Assert.InRange(session.ExpiresAt, DateTime.UtcNow.AddMinutes(119),
            DateTime.UtcNow.AddMinutes(121));
    }

    [SkippableFact]
    public async Task Confirm_ShouldRejectWrongCode_AndKeepUserUnverified()
    {
        await RegisterAsync();

        var response = await ConfirmAsync("000000000000");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = await db.Users.SingleAsync();
        Assert.Null(user.Email);
        Assert.False(await db.Sessions.AnyAsync());
    }

    [SkippableFact]
    public async Task Confirm_ShouldBeSingleUse()
    {
        await RegisterAsync();
        var code = TestServices.ExtractCode(_factory.Email);

        var first = await ConfirmAsync(code);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var second = await ConfirmAsync(code);
        Assert.Equal(HttpStatusCode.BadRequest, second.StatusCode);

        using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(1, await db.Users.CountAsync());
    }

    [SkippableFact]
    public async Task Confirm_ShouldRejectRequestWithoutRegisterCookie()
    {
        using var client = CreateClient(_factory);

        var response = await client.PostAsJsonAsync(
            "/api/auth/register/confirm",
            new ConfirmRequest("123456789012", false));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [SkippableFact]
    public async Task RegistrationFlow_ShouldWorkEndToEnd()
    {
        var register = await RegisterAsync("flowuser", "Flow@Example.COM");
        Assert.Equal(HttpStatusCode.Accepted, register.StatusCode);

        var message = Assert.Single(_factory.Email.Messages);
        Assert.Equal("flow@example.com", message.To);

        var code = TestServices.ExtractCode(_factory.Email);
        var confirm = await ConfirmAsync(code);
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);

        var confirmed = await ReadUserAsync(confirm);
        Assert.Equal("flowuser", confirmed.Username);
        Assert.Equal("flow@example.com", confirmed.Email);
        Assert.False(string.IsNullOrWhiteSpace(
            GetCookieValue(confirm, SessionAuthenticationHandler.SessionCookieName)));

        using (var scope = CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var user = await db.Users.SingleAsync();
            Assert.Equal(confirmed.Id, user.Id);
            Assert.True(new StatefulHashService().Verify(user.Hash, Password));
            Assert.Equal(1, await db.Sessions.CountAsync());
        }

        var logout = await _client.PostAsync("/api/auth/logout", content: null);
        Assert.Equal(HttpStatusCode.NoContent, logout.StatusCode);

        using (var scope = CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(1, await db.Users.CountAsync());
            Assert.Equal(0, await db.Sessions.CountAsync());
        }

        var login = await _client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("FLOW@EXAMPLE.COM", Password, false));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);

        var loggedIn = await ReadUserAsync(login);
        Assert.Equal(confirmed.Id, loggedIn.Id);
        Assert.Equal(confirmed.Username, loggedIn.Username);
        Assert.Equal(confirmed.Email, loggedIn.Email);

        using (var scope = CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(1, await db.Sessions.CountAsync());
        }
    }

    [SkippableFact]
    public async Task Register_ShouldRejectDuplicateEmail()
    {
        await RegisterAsync(username: "first", email: "new@example.com");

        var response = await RegisterAsync(username: "second", email: "new@example.com");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Single(_factory.Email.Messages);
    }

    [SkippableFact]
    public async Task Register_ShouldRejectDuplicateUsername()
    {
        await RegisterAsync(username: "newuser", email: "first@example.com");

        var response = await RegisterAsync(username: "newuser", email: "second@example.com");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Single(_factory.Email.Messages);
    }

    [SkippableFact]
    public async Task Login_ShouldAcceptEmail()
    {
        var registered = await RegisterAndConfirmAsync();
        using var client = CreateClient(_factory);

        var response = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("new@example.com", Password, false));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var user = await ReadUserAsync(response);
        Assert.Equal(registered.Id, user.Id);
        Assert.Equal(registered.Username, user.Username);
        Assert.Equal(registered.Email, user.Email);
    }

    [SkippableFact]
    public async Task Login_ShouldAcceptEmailInDifferentCase()
    {
        var registered = await RegisterAndConfirmAsync();
        using var client = CreateClient(_factory);

        var response = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(" New@Example.COM ", Password, false));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var user = await ReadUserAsync(response);
        Assert.Equal(registered.Id, user.Id);
        Assert.Equal(registered.Email, user.Email);
    }

    [SkippableFact]
    public async Task Login_ShouldAcceptUsername()
    {
        var registered = await RegisterAndConfirmAsync();
        using var client = CreateClient(_factory);

        var response = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("newuser", Password, false));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var user = await ReadUserAsync(response);
        Assert.Equal(registered.Id, user.Id);
        Assert.Equal(registered.Username, user.Username);
        Assert.Equal(registered.Email, user.Email);
    }

    [SkippableFact]
    public async Task Login_ShouldRejectWrongPassword()
    {
        await RegisterAndConfirmAsync();
        using var client = CreateClient(_factory);

        var response = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("new@example.com", "wrong-password", false));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Wrong identifier or password", await response.Content.ReadAsStringAsync());
    }

    [SkippableFact]
    public async Task Login_ShouldRejectUnknownIdentifier()
    {
        var response = await LoginAsync("missing@example.com");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Wrong identifier or password", await response.Content.ReadAsStringAsync());
    }

    [SkippableFact]
    public async Task Login_ShouldRejectMalformedIdentifier()
    {
        var response = await LoginAsync("not an email or username");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("Invalid identifier", await response.Content.ReadAsStringAsync());
    }

    [SkippableFact]
    public async Task Login_ShouldReplaceExistingSession()
    {
        await RegisterAndConfirmAsync();

        string oldTokenHash;
        using (var scope = CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            oldTokenHash = (await db.Sessions.SingleAsync()).TokenHash;
        }

        var response = await LoginAsync("new@example.com");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var newToken = GetCookieValue(response, SessionAuthenticationHandler.SessionCookieName);
        var newTokenHash = new StatelessHashService().Hash(newToken);

        using (var scope = CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var session = await db.Sessions.SingleAsync();
            Assert.Equal(newTokenHash, session.TokenHash);
            Assert.NotEqual(oldTokenHash, session.TokenHash);
        }
    }

    [SkippableFact]
    public async Task Login_ShouldUseLongSessionLifetime_WhenRememberMeIsTrue()
    {
        await RegisterAndConfirmAsync();
        using var client = CreateClient(_factory);

        var response = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("new@example.com", Password, true));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var token = GetCookieValue(response, SessionAuthenticationHandler.SessionCookieName);
        var tokenHash = new StatelessHashService().Hash(token);

        using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var session = await db.Sessions.SingleAsync(s => s.TokenHash == tokenHash);
        Assert.True(session.ExpiresAt > DateTime.UtcNow.AddDays(29));
    }

    [SkippableFact]
    public async Task Logout_ShouldRevokeSession()
    {
        await RegisterAndConfirmAsync();

        using (var scope = CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(1, await db.Sessions.CountAsync());
        }

        var response = await _client.PostAsync("/api/auth/logout", content: null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        using (var scope = CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(0, await db.Sessions.CountAsync());
        }
    }

    [SkippableFact]
    public async Task Logout_WithoutSession_ShouldReturnNoContent()
    {
        using var client = CreateClient(_factory);

        var response = await client.PostAsync("/api/auth/logout", content: null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
    }

    [SkippableFact]
    public async Task Logout_ShouldRemoveExpiredSession_AndDeleteCookie()
    {
        await RegisterAndConfirmAsync();

        using (var scope = CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var session = await db.Sessions.SingleAsync();
            session.ExpiresAt = DateTime.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
        }

        var response = await _client.PostAsync("/api/auth/logout", content: null);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), cookie =>
            cookie.Contains(SessionAuthenticationHandler.SessionCookieName) &&
            cookie.Contains("expires=Thu, 01 Jan 1970"));

        using (var scope = CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(0, await db.Sessions.CountAsync());
        }
    }

    [SkippableFact]
    public async Task Confirm_ShouldUseLongSessionLifetime_WhenRememberMeIsTrue()
    {
        await RegisterAndConfirmAsync(rememberMe: true);

        using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var session = await db.Sessions.SingleAsync();

        Assert.True(session.ExpiresAt > DateTime.UtcNow.AddDays(29));
    }

    [SkippableFact]
    public async Task Confirm_ShouldUseShortSessionLifetime_WhenRememberMeIsFalse()
    {
        await RegisterAndConfirmAsync(rememberMe: false);

        using var scope = CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var session = await db.Sessions.SingleAsync();

        Assert.True(session.ExpiresAt < DateTime.UtcNow.AddDays(1));
        Assert.True(session.ExpiresAt > DateTime.UtcNow.AddHours(1));
    }

    private sealed record RegisterRequest(string Username, string Email, string Password);

    private sealed record ConfirmRequest(
        string Code,
        [property: JsonPropertyName("remember_me")]
        bool RememberMe);

    private sealed record LoginRequest(
        string Identifier,
        string Password,
        [property: JsonPropertyName("remember_me")]
        bool RememberMe);
}
