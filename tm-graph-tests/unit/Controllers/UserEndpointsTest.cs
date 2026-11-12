using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using tm_graph_src;
using tm_graph_src.Controllers;

namespace tm_graph_tests.Controllers;

public class UserEndpointsTest : IDisposable
{
    private const string Password = "password123";

    private readonly UserApiFactory _factory = new();
    private readonly HttpClient _client;

    public UserEndpointsTest()
    {
        _client = CreateClient(_factory);
    }

    public void Dispose()
    {
        _client.Dispose();
        _factory.Dispose();
    }

    [Fact]
    public async Task GetMe_ShouldReturnCurrentUser()
    {
        var registered = await RegisterAndConfirmAsync();

        var response = await _client.GetAsync("/api/user/me");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var user = await ReadUserAsync(response);
        Assert.Equal(registered, user);
    }

    [Fact]
    public async Task GetMe_WithoutSession_ShouldReturnUnauthorized()
    {
        using var anonymous = CreateClient(_factory);

        var response = await anonymous.GetAsync("/api/user/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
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

    [Fact]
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

    [Fact]
    public async Task ChangeUsername_WithoutSession_ShouldReturnUnauthorized()
    {
        using var anonymous = CreateClient(_factory);

        var response = await anonymous.PostAsJsonAsync("/api/user/username", "newname");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static HttpClient CreateClient(UserApiFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = true
        });

    private async Task<PublicUserDto> RegisterAndConfirmAsync(
        string username = "newuser",
        string email = "new@example.com")
    {
        var register = await _client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest(username, email, Password));
        Assert.Equal(HttpStatusCode.Accepted, register.StatusCode);

        var code = TestServices.ExtractCode(_factory.Email);
        var confirm = await _client.PostAsJsonAsync("/api/auth/confirm", new ConfirmRequest(code, false));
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

    private sealed record ConfirmRequest(
        string Code,
        [property: JsonPropertyName("remember_me")]
        bool RememberMe);
}
