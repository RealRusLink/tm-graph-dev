using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using tm_graph_src;
using tm_graph_src.Controllers;

namespace tm_graph_tests.Controllers;

public class UserEndpointsTest : IAsyncLifetime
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

    [SkippableFact]
    public async Task GetMe_ShouldReturnCurrentUser()
    {
        var registered = await RegisterAndConfirmAsync();

        var response = await _client.GetAsync("/api/user/me");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var user = await ReadUserAsync(response);
        Assert.Equal(registered, user);
    }

    [SkippableFact]
    public async Task GetMe_WithoutSession_ShouldReturnUnauthorized()
    {
        using var anonymous = CreateClient(_factory);

        var response = await anonymous.GetAsync("/api/user/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [SkippableFact]
    public async Task ChangeUsername_ShouldPersistOnlyUsername()
    {
        var registered = await RegisterAndConfirmAsync();
        string originalHash;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            originalHash = (await db.Users.SingleAsync(u => u.Id == registered.Id)).Hash;
        }

        var response = await _client.PostAsJsonAsync("/api/user/username", "newname");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = await ReadUserAsync(response);
        Assert.Equal(registered.Id, updated.Id);
        Assert.Equal("newname", updated.Username);
        Assert.Equal(registered.Email, updated.Email);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var stored = await db.Users.SingleAsync(u => u.Id == registered.Id);
            Assert.Equal("newname", stored.Username);
            Assert.Equal(registered.Email, stored.Email);
            Assert.Equal(originalHash, stored.Hash);
        }

        var me = await _client.GetAsync("/api/user/me");
        Assert.Equal(HttpStatusCode.OK, me.StatusCode);
        Assert.Equal("newname", (await ReadUserAsync(me)).Username);
    }

    [SkippableFact]
    public async Task ChangeUsername_WithInvalidUsername_ShouldReturnBadRequest_AndKeepOldValue()
    {
        var registered = await RegisterAndConfirmAsync();

        var response = await _client.PostAsJsonAsync("/api/user/username", "bad name!");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stored = await db.Users.SingleAsync(u => u.Id == registered.Id);
        Assert.Equal(registered.Username, stored.Username);
    }

    [SkippableFact]
    public async Task ChangeUsername_WithoutSession_ShouldReturnUnauthorized()
    {
        using var anonymous = CreateClient(_factory);

        var response = await anonymous.PostAsJsonAsync("/api/user/username", "newname");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [SkippableFact]
    public async Task ChangeUsername_WithDuplicateUsername_ShouldReturnConflict()
    {
        await RegisterAndConfirmAsync("firstuser", "first@example.com");

        using var second = CreateClient(_factory);
        await RegisterAndConfirmAsync(second, "seconduser", "second@example.com");

        var response = await second.PostAsJsonAsync("/api/user/username", "firstuser");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [SkippableFact]
    public async Task ChangeEmail_ShouldVerifyCodeAndPersistNewEmail()
    {
        var registered = await RegisterAndConfirmAsync();

        var request = await _client.PostAsJsonAsync("/api/user/email", new ChangeEmailRequest("changed@example.com"));
        Assert.Equal(HttpStatusCode.OK, request.StatusCode);

        var code = TestServices.ExtractCode(_factory.Email);
        var confirm = await _client.PostAsJsonAsync("/api/user/email/confirm", new CodeRequest(code));

        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);
        var updated = await ReadUserAsync(confirm);
        Assert.Equal(registered.Id, updated.Id);
        Assert.Equal("changed@example.com", updated.Email);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stored = await db.Users.SingleAsync(u => u.Id == registered.Id);
        Assert.Equal("changed@example.com", stored.Email);
    }

    [SkippableFact]
    public async Task ChangeEmail_WithoutVerificationCookie_ShouldReturnUnauthorized()
    {
        await RegisterAndConfirmAsync();

        var response = await _client.PostAsJsonAsync("/api/user/email/confirm", new CodeRequest("123456789012"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [SkippableFact]
    public async Task ChangeEmail_ShouldNormalizeEmail()
    {
        var registered = await RegisterAndConfirmAsync();

        var request = await _client.PostAsJsonAsync("/api/user/email", new ChangeEmailRequest(" Changed@Example.COM "));
        Assert.Equal(HttpStatusCode.OK, request.StatusCode);

        var code = TestServices.ExtractCode(_factory.Email);
        var confirm = await _client.PostAsJsonAsync("/api/user/email/confirm", new CodeRequest(code));

        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);
        var updated = await ReadUserAsync(confirm);
        Assert.Equal(registered.Id, updated.Id);
        Assert.Equal("changed@example.com", updated.Email);
    }

    [SkippableFact]
    public async Task ChangeEmail_WithDuplicateEmail_ShouldReturnConflict()
    {
        await RegisterAndConfirmAsync("firstuser", "first@example.com");

        using var second = CreateClient(_factory);
        await RegisterAndConfirmAsync(second, "seconduser", "second@example.com");

        var response = await second.PostAsJsonAsync("/api/user/email", new ChangeEmailRequest("first@example.com"));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [SkippableFact]
    public async Task ChangeEmail_WhenVerificationAlreadyInProgress_ShouldReturnConflict()
    {
        await RegisterAndConfirmAsync();

        var first = await _client.PostAsJsonAsync("/api/user/email", new ChangeEmailRequest("first-change@example.com"));
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var second = await _client.PostAsJsonAsync("/api/user/email", new ChangeEmailRequest("first-change@example.com"));
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [SkippableFact]
    public async Task ChangeEmail_WithWrongCode_ShouldReturnBadRequest_AndKeepOldEmail()
    {
        var registered = await RegisterAndConfirmAsync();
        await _client.PostAsJsonAsync("/api/user/email", new ChangeEmailRequest("changed@example.com"));

        var confirm = await _client.PostAsJsonAsync("/api/user/email/confirm", new CodeRequest("000000000000"));
        Assert.Equal(HttpStatusCode.BadRequest, confirm.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stored = await db.Users.SingleAsync(u => u.Id == registered.Id);
        Assert.Equal("new@example.com", stored.Email);
    }

    [SkippableFact]
    public async Task ChangeEmail_WithoutSession_ShouldReturnUnauthorized()
    {
        using var anonymous = CreateClient(_factory);

        var response = await anonymous.PostAsJsonAsync("/api/user/email", new ChangeEmailRequest("changed@example.com"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [SkippableFact]
    public async Task ChangeEmailConfirm_WithoutSession_ShouldReturnUnauthorized()
    {
        using var anonymous = CreateClient(_factory);

        var response = await anonymous.PostAsJsonAsync("/api/user/email/confirm", new CodeRequest("123456789012"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [SkippableFact]
    public async Task ChangePassword_ShouldUpdateHashAfterCodeConfirmation()
    {
        await RegisterAndConfirmAsync();

        var request = await _client.PostAsync("/api/user/password", null);
        Assert.Equal(HttpStatusCode.OK, request.StatusCode);

        var code = TestServices.ExtractCode(_factory.Email);
        var confirm = await _client.PostAsJsonAsync(
            "/api/user/password/confirm",
            new ChangePasswordRequest(code, "newpassword456"));

        Assert.Equal(HttpStatusCode.NoContent, confirm.StatusCode);

        var oldPassword = await _client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("new@example.com", Password, false));
        Assert.Equal(HttpStatusCode.BadRequest, oldPassword.StatusCode);

        var newPassword = await _client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("new@example.com", "newpassword456", false));
        Assert.Equal(HttpStatusCode.OK, newPassword.StatusCode);
    }

    [SkippableFact]
    public async Task ChangePassword_WithWrongCode_ShouldReturnBadRequest_AndKeepOldPassword()
    {
        await RegisterAndConfirmAsync();
        await _client.PostAsync("/api/user/password", null);

        var confirm = await _client.PostAsJsonAsync(
            "/api/user/password/confirm",
            new ChangePasswordRequest("000000000000", "newpassword456"));
        Assert.Equal(HttpStatusCode.BadRequest, confirm.StatusCode);

        var login = await _client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("new@example.com", Password, false));
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
    }

    [SkippableFact]
    public async Task ChangePassword_WithoutVerificationCookie_ShouldReturnUnauthorized()
    {
        await RegisterAndConfirmAsync();

        var response = await _client.PostAsJsonAsync(
            "/api/user/password/confirm",
            new ChangePasswordRequest("123456789012", "newpassword456"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [SkippableFact]
    public async Task ChangePassword_WhenVerificationAlreadyInProgress_ShouldReturnConflict()
    {
        await RegisterAndConfirmAsync();

        var first = await _client.PostAsync("/api/user/password", null);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);

        var second = await _client.PostAsync("/api/user/password", null);
        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
    }

    [SkippableFact]
    public async Task ChangePassword_WithoutSession_ShouldReturnUnauthorized()
    {
        using var anonymous = CreateClient(_factory);

        var response = await anonymous.PostAsync("/api/user/password", null);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [SkippableFact]
    public async Task ChangePasswordConfirm_WithoutSession_ShouldReturnUnauthorized()
    {
        using var anonymous = CreateClient(_factory);

        var response = await anonymous.PostAsJsonAsync(
            "/api/user/password/confirm",
            new ChangePasswordRequest("123456789012", "newpassword456"));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [SkippableFact]
    public async Task ChangePasswordConfirm_WithTooShortPassword_ShouldReturnBadRequest()
    {
        await RegisterAndConfirmAsync();
        await _client.PostAsync("/api/user/password", null);
        var code = TestServices.ExtractCode(_factory.Email);

        var response = await _client.PostAsJsonAsync(
            "/api/user/password/confirm",
            new ChangePasswordRequest(code, "short"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static HttpClient CreateClient(AppApiFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = true
        });

    private Task<PublicUserDto> RegisterAndConfirmAsync(
        string username = "newuser",
        string email = "new@example.com") =>
        RegisterAndConfirmAsync(_client, username, email);

    private async Task<PublicUserDto> RegisterAndConfirmAsync(
        HttpClient client,
        string username = "newuser",
        string email = "new@example.com")
    {
        var register = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest(username, email, Password));
        Assert.Equal(HttpStatusCode.Accepted, register.StatusCode);

        var code = TestServices.ExtractCode(_factory.Email);
        var confirm = await client.PostAsJsonAsync("/api/auth/register/confirm", new ConfirmRequest(code, false));
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);

        return await ReadUserAsync(confirm);
    }

    private static async Task<PublicUserDto> ReadUserAsync(HttpResponseMessage response)
    {
        var user = await response.Content.ReadFromJsonAsync<PublicUserDto>();
        Assert.NotNull(user);
        return user;
    }

    private sealed record RegisterRequest(string Username, string Email, string Password);

    private sealed record ChangeEmailRequest(string NewEmail);

    private sealed record CodeRequest(string Code);

    private sealed record ChangePasswordRequest(string Code, string Password);

    private sealed record LoginRequest(string Identifier, string Password, bool RememberMe);

    private sealed record ConfirmRequest(
        string Code,
        [property: JsonPropertyName("remember_me")]
        bool RememberMe);
}
