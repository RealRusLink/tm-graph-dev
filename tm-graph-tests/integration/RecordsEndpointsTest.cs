using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using tm_graph_src;
using tm_graph_src.Controllers;

namespace tm_graph_tests.Controllers;

public class RecordsEndpointsTest : IAsyncLifetime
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
    public async Task CreateRecord_ShouldPersistForCurrentUser()
    {
        var user = await RegisterAndConfirmAsync(_client);

        var response = await _client.PostAsJsonAsync(
            "/api/records",
            new RecordRequest("root", null, "root description"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await ReadRecordAsync(response);
        Assert.Equal("root", created.Name);
        Assert.Null(created.ParentId);
        Assert.Equal("root description", created.Description);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stored = await db.Records.SingleAsync(r => r.Id == created.Id);
        Assert.Equal(user.Id, stored.UserId);
        Assert.Equal("root", stored.Name);
    }

    [SkippableFact]
    public async Task CreateRecord_WithParent_ShouldSetParentId()
    {
        await RegisterAndConfirmAsync(_client);
        var parent = await CreateRecordAsync("parent");

        var response = await _client.PostAsJsonAsync(
            "/api/records",
            new RecordRequest("child", parent.Id, null));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var created = await ReadRecordAsync(response);
        Assert.Equal(parent.Id, created.ParentId);
    }

    [SkippableFact]
    public async Task CreateRecord_WithMissingParent_ShouldReturnBadRequest()
    {
        await RegisterAndConfirmAsync(_client);

        var response = await _client.PostAsJsonAsync(
            "/api/records",
            new RecordRequest("child", Guid.NewGuid().ToString(), null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [SkippableFact]
    public async Task CreateRecord_WithAnotherUsersParent_ShouldReturnBadRequest()
    {
        await RegisterAndConfirmAsync(_client, "firstuser", "first@example.com");
        var foreignParent = await CreateRecordAsync("foreign");

        using var second = CreateClient(_factory);
        await RegisterAndConfirmAsync(second, "seconduser", "second@example.com");

        var response = await second.PostAsJsonAsync(
            "/api/records",
            new RecordRequest("child", foreignParent.Id, null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [SkippableFact]
    public async Task CreateRecord_WithEmptyName_ShouldReturnBadRequest()
    {
        await RegisterAndConfirmAsync(_client);

        var response = await _client.PostAsJsonAsync(
            "/api/records",
            new RecordRequest("", null, null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [SkippableFact]
    public async Task CreateRecord_WithoutSession_ShouldReturnUnauthorized()
    {
        using var anonymous = CreateClient(_factory);

        var response = await anonymous.PostAsJsonAsync(
            "/api/records",
            new RecordRequest("root", null, null));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [SkippableFact]
    public async Task GetRecords_ShouldReturnOnlyCurrentUsersRecords()
    {
        await RegisterAndConfirmAsync(_client, "firstuser", "first@example.com");
        var own = await CreateRecordAsync("own");

        using var second = CreateClient(_factory);
        await RegisterAndConfirmAsync(second, "seconduser", "second@example.com");
        var foreign = await CreateRecordAsync(second, "foreign");

        var response = await _client.GetAsync("/api/records");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var records = await ReadRecordsAsync(response);
        Assert.Contains(records, r => r.Id == own.Id);
        Assert.DoesNotContain(records, r => r.Id == foreign.Id);
    }

    [SkippableFact]
    public async Task GetRecords_WithoutSession_ShouldReturnUnauthorized()
    {
        using var anonymous = CreateClient(_factory);

        var response = await anonymous.GetAsync("/api/records");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [SkippableFact]
    public async Task GetRecord_WithoutSession_ShouldReturnUnauthorized()
    {
        using var anonymous = CreateClient(_factory);

        var response = await anonymous.GetAsync($"/api/records/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [SkippableFact]
    public async Task GetRecord_ShouldReturnOwnRecord()
    {
        await RegisterAndConfirmAsync(_client);
        var created = await CreateRecordAsync("root", "description");

        var response = await _client.GetAsync($"/api/records/{created.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(created, await ReadRecordAsync(response));
    }

    [SkippableFact]
    public async Task GetRecord_ForAnotherUsersRecord_ShouldReturnNotFound()
    {
        await RegisterAndConfirmAsync(_client, "firstuser", "first@example.com");
        var foreign = await CreateRecordAsync("foreign");

        using var second = CreateClient(_factory);
        await RegisterAndConfirmAsync(second, "seconduser", "second@example.com");

        var response = await second.GetAsync($"/api/records/{foreign.Id}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [SkippableFact]
    public async Task GetRecord_ForMissingRecord_ShouldReturnNotFound()
    {
        await RegisterAndConfirmAsync(_client);

        var response = await _client.GetAsync($"/api/records/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [SkippableFact]
    public async Task UpdateRecord_ShouldPersistChanges()
    {
        await RegisterAndConfirmAsync(_client);
        var created = await CreateRecordAsync("old", "old description");

        var response = await _client.PutAsJsonAsync(
            $"/api/records/{created.Id}",
            new RecordRequest("new", null, "new description"));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var get = await _client.GetAsync($"/api/records/{created.Id}");
        var updated = await ReadRecordAsync(get);
        Assert.Equal("new", updated.Name);
        Assert.Equal("new description", updated.Description);
    }

    [SkippableFact]
    public async Task UpdateRecord_WithSelfParent_ShouldReturnBadRequest()
    {
        await RegisterAndConfirmAsync(_client);
        var created = await CreateRecordAsync("root");

        var response = await _client.PutAsJsonAsync(
            $"/api/records/{created.Id}",
            new RecordRequest("root", created.Id, null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);

        var get = await _client.GetAsync($"/api/records/{created.Id}");
        Assert.Null((await ReadRecordAsync(get)).ParentId);
    }

    [SkippableFact]
    public async Task UpdateRecord_UnderOwnDescendant_ShouldReturnBadRequest()
    {
        await RegisterAndConfirmAsync(_client);
        var root = await CreateRecordAsync("root");
        var child = await CreateRecordAsync("child", parentId: root.Id);
        var grandchild = await CreateRecordAsync("grandchild", parentId: child.Id);

        var response = await _client.PutAsJsonAsync(
            $"/api/records/{root.Id}",
            new RecordRequest("root", grandchild.Id, null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [SkippableFact]
    public async Task UpdateRecord_ToAnotherUsersParent_ShouldReturnBadRequest()
    {
        await RegisterAndConfirmAsync(_client, "firstuser", "first@example.com");
        var foreignParent = await CreateRecordAsync("foreign");

        using var second = CreateClient(_factory);
        await RegisterAndConfirmAsync(second, "seconduser", "second@example.com");
        var own = await CreateRecordAsync(second, "own");

        var response = await second.PutAsJsonAsync(
            $"/api/records/{own.Id}",
            new RecordRequest("own", foreignParent.Id, null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [SkippableFact]
    public async Task UpdateRecord_ForMissingRecord_ShouldReturnNotFound()
    {
        await RegisterAndConfirmAsync(_client);

        var response = await _client.PutAsJsonAsync(
            $"/api/records/{Guid.NewGuid()}",
            new RecordRequest("new", null, null));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [SkippableFact]
    public async Task UpdateRecord_ForAnotherUsersRecord_ShouldReturnNotFound()
    {
        await RegisterAndConfirmAsync(_client, "firstuser", "first@example.com");
        var foreign = await CreateRecordAsync("foreign");

        using var second = CreateClient(_factory);
        await RegisterAndConfirmAsync(second, "seconduser", "second@example.com");

        var response = await second.PutAsJsonAsync(
            $"/api/records/{foreign.Id}",
            new RecordRequest("hijacked", null, null));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [SkippableFact]
    public async Task UpdateRecord_WithoutSession_ShouldReturnUnauthorized()
    {
        using var anonymous = CreateClient(_factory);

        var response = await anonymous.PutAsJsonAsync(
            $"/api/records/{Guid.NewGuid()}",
            new RecordRequest("new", null, null));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [SkippableFact]
    public async Task UpdateRecord_WhenParentChanges_ShouldDeleteRecordConnections()
    {
        await RegisterAndConfirmAsync(_client);
        var oldParent = await CreateRecordAsync("oldParent");
        var newParent = await CreateRecordAsync("newParent");
        var first = await CreateRecordAsync("first", parentId: oldParent.Id);
        var second = await CreateRecordAsync("second", parentId: oldParent.Id);

        var connectResponse = await _client.PostAsJsonAsync(
            "/api/connections",
            new CreateConnection(first.Id, second.Id));
        Assert.Equal(HttpStatusCode.Created, connectResponse.StatusCode);

        var updateResponse = await _client.PutAsJsonAsync(
            $"/api/records/{first.Id}",
            new RecordRequest("first", newParent.Id, null));
        Assert.Equal(HttpStatusCode.NoContent, updateResponse.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.Connections.AnyAsync(c => c.FromId == first.Id || c.ToId == first.Id));
    }

    [SkippableFact]
    public async Task UpdateRecord_WhenParentDoesNotChange_ShouldKeepRecordConnections()
    {
        await RegisterAndConfirmAsync(_client);
        var first = await CreateRecordAsync("first");
        var second = await CreateRecordAsync("second");

        var connectResponse = await _client.PostAsJsonAsync(
            "/api/connections",
            new CreateConnection(first.Id, second.Id));
        Assert.Equal(HttpStatusCode.Created, connectResponse.StatusCode);

        var updateResponse = await _client.PutAsJsonAsync(
            $"/api/records/{first.Id}",
            new RecordRequest("first-renamed", null, "updated"));
        Assert.Equal(HttpStatusCode.NoContent, updateResponse.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True(await db.Connections.AnyAsync(c => c.FromId == first.Id && c.ToId == second.Id));
    }

    [SkippableFact]
    public async Task DeleteRecord_ShouldRemoveRecord()
    {
        await RegisterAndConfirmAsync(_client);
        var created = await CreateRecordAsync("root");

        var response = await _client.DeleteAsync($"/api/records/{created.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        var get = await _client.GetAsync($"/api/records/{created.Id}");
        Assert.Equal(HttpStatusCode.NotFound, get.StatusCode);
    }

    [SkippableFact]
    public async Task DeleteRecord_ShouldCascadeChildren()
    {
        await RegisterAndConfirmAsync(_client);
        var root = await CreateRecordAsync("root");
        var child = await CreateRecordAsync("child", parentId: root.Id);

        var response = await _client.DeleteAsync($"/api/records/{root.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.Records.AnyAsync(r => r.Id == root.Id));
        Assert.False(await db.Records.AnyAsync(r => r.Id == child.Id));
    }

    [SkippableFact]
    public async Task DeleteRecord_ForAnotherUsersRecord_ShouldReturnNotFound()
    {
        await RegisterAndConfirmAsync(_client, "firstuser", "first@example.com");
        var foreign = await CreateRecordAsync("foreign");

        using var second = CreateClient(_factory);
        await RegisterAndConfirmAsync(second, "seconduser", "second@example.com");

        var response = await second.DeleteAsync($"/api/records/{foreign.Id}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True(await db.Records.AnyAsync(r => r.Id == foreign.Id));
    }

    [SkippableFact]
    public async Task DeleteRecord_ForMissingRecord_ShouldReturnNotFound()
    {
        await RegisterAndConfirmAsync(_client);

        var response = await _client.DeleteAsync($"/api/records/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [SkippableFact]
    public async Task DeleteRecord_WithoutSession_ShouldReturnUnauthorized()
    {
        using var anonymous = CreateClient(_factory);

        var response = await anonymous.DeleteAsync($"/api/records/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [SkippableFact]
    public async Task DeleteRecord_ShouldCascadeDeleteConnections()
    {
        await RegisterAndConfirmAsync(_client);
        var first = await CreateRecordAsync("first");
        var second = await CreateRecordAsync("second");

        var connectResponse = await _client.PostAsJsonAsync(
            "/api/connections",
            new CreateConnection(first.Id, second.Id));
        Assert.Equal(HttpStatusCode.Created, connectResponse.StatusCode);

        var deleteResponse = await _client.DeleteAsync($"/api/records/{first.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.False(await db.Connections.AnyAsync());
    }

    [SkippableFact]
    public async Task GetChildrenIds_ShouldReturnDirectChildrenOnly()
    {
        await RegisterAndConfirmAsync(_client);
        var root = await CreateRecordAsync("root");
        var child = await CreateRecordAsync("child", parentId: root.Id);
        await CreateRecordAsync("grandchild", parentId: child.Id);
        await CreateRecordAsync("unrelated");

        var response = await _client.GetAsync($"/api/records/{root.Id}/children");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var ids = await response.Content.ReadFromJsonAsync<List<string>>();
        Assert.NotNull(ids);
        Assert.Equal(new[] { child.Id }, ids);
    }

    [SkippableFact]
    public async Task GetChildrenIds_WithoutChildren_ShouldReturnEmptyList()
    {
        await RegisterAndConfirmAsync(_client);
        var root = await CreateRecordAsync("root");

        var response = await _client.GetAsync($"/api/records/{root.Id}/children");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var ids = await response.Content.ReadFromJsonAsync<List<string>>();
        Assert.NotNull(ids);
        Assert.Empty(ids);
    }

    [SkippableFact]
    public async Task GetChildrenIds_ForAnotherUsersRecord_ShouldReturnNotFound()
    {
        await RegisterAndConfirmAsync(_client, "firstuser", "first@example.com");
        var foreign = await CreateRecordAsync("foreign");

        using var second = CreateClient(_factory);
        await RegisterAndConfirmAsync(second, "seconduser", "second@example.com");

        var response = await second.GetAsync($"/api/records/{foreign.Id}/children");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [SkippableFact]
    public async Task GetChildrenIds_ForMissingRecord_ShouldReturnNotFound()
    {
        await RegisterAndConfirmAsync(_client);

        var response = await _client.GetAsync($"/api/records/{Guid.NewGuid()}/children");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [SkippableFact]
    public async Task GetChildrenIds_WithoutSession_ShouldReturnUnauthorized()
    {
        using var anonymous = CreateClient(_factory);

        var response = await anonymous.GetAsync($"/api/records/{Guid.NewGuid()}/children");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    private static HttpClient CreateClient(AppApiFactory factory) =>
        factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false,
            HandleCookies = true
        });

    private async Task<PublicUserDto> RegisterAndConfirmAsync(
        HttpClient client,
        string username = "recorduser",
        string email = "records@example.com")
    {
        var register = await client.PostAsJsonAsync(
            "/api/auth/register",
            new RegisterRequest(username, email, Password));
        Assert.Equal(HttpStatusCode.Accepted, register.StatusCode);

        var code = TestServices.ExtractCode(_factory.Email);
        var confirm = await client.PostAsJsonAsync("/api/auth/register/confirm", new ConfirmRequest(code, false));
        Assert.Equal(HttpStatusCode.OK, confirm.StatusCode);

        var user = await confirm.Content.ReadFromJsonAsync<PublicUserDto>();
        Assert.NotNull(user);
        return user;
    }

    private Task<PublicRecord> CreateRecordAsync(
        string name,
        string? description = null,
        string? parentId = null) =>
        CreateRecordAsync(_client, name, description, parentId);

    private static async Task<PublicRecord> CreateRecordAsync(
        HttpClient client,
        string name,
        string? description = null,
        string? parentId = null)
    {
        var response = await client.PostAsJsonAsync(
            "/api/records",
            new RecordRequest(name, parentId, description));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ReadRecordAsync(response);
    }

    private static async Task<PublicRecord> ReadRecordAsync(HttpResponseMessage response)
    {
        var record = await response.Content.ReadFromJsonAsync<PublicRecord>();
        Assert.NotNull(record);
        return record;
    }

    private static async Task<List<PublicRecord>> ReadRecordsAsync(HttpResponseMessage response)
    {
        var records = await response.Content.ReadFromJsonAsync<List<PublicRecord>>();
        Assert.NotNull(records);
        return records;
    }

    private sealed record RecordRequest(string Name, string? ParentId, string? Description);

    private sealed record RegisterRequest(string Username, string Email, string Password);

    private sealed record ConfirmRequest(string Code, bool RememberMe);
}
