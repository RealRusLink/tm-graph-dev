using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using tm_graph_src;
using tm_graph_src.Controllers;

namespace tm_graph_tests.Controllers;

public class ConnectionsEndpointsTest : IAsyncLifetime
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
    public async Task CreateConnection_ShouldPersistConnection()
    {
        await RegisterAndConfirmAsync(_client);
        var (_, from, to) = await CreateSiblingRecordsAsync(_client);

        var response = await _client.PostAsJsonAsync(
            "/api/connections",
            new CreateConnection(from.Id, to.Id));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var fromConnections = await GetConnectionsFromAsync(_client, from.Id);
        var connection = Assert.Single(fromConnections);
        Assert.Equal(from.Id, connection.from);
        Assert.Equal(to.Id, connection.to);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var stored = await db.Connections.SingleAsync(c => c.Id == connection.connectionId);
        Assert.Equal(from.Id, stored.FromId);
        Assert.Equal(to.Id, stored.ToId);
    }

    [SkippableFact]
    public async Task CreateConnection_ForRootRecords_ShouldSucceed()
    {
        await RegisterAndConfirmAsync(_client);
        var first = await CreateRecordAsync(_client, "first");
        var second = await CreateRecordAsync(_client, "second");

        var response = await _client.PostAsJsonAsync(
            "/api/connections",
            new CreateConnection(first.Id, second.Id));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Single(await GetConnectionsFromAsync(_client, first.Id));
    }

    [SkippableFact]
    public async Task CreateConnection_ToItself_ShouldReturnBadRequest()
    {
        await RegisterAndConfirmAsync(_client);
        var (_, from, _) = await CreateSiblingRecordsAsync(_client);

        var response = await _client.PostAsJsonAsync(
            "/api/connections",
            new CreateConnection(from.Id, from.Id));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [SkippableFact]
    public async Task CreateConnection_WithMissingRecord_ShouldReturnNotFound()
    {
        await RegisterAndConfirmAsync(_client);
        var (_, from, _) = await CreateSiblingRecordsAsync(_client);

        var response = await _client.PostAsJsonAsync(
            "/api/connections",
            new CreateConnection(from.Id, Guid.NewGuid().ToString()));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [SkippableFact]
    public async Task CreateConnection_WithAnotherUsersRecord_ShouldReturnForbidden()
    {
        await RegisterAndConfirmAsync(_client, "firstuser", "first@example.com");
        var (_, foreignFrom, foreignTo) = await CreateSiblingRecordsAsync(_client);

        using var second = CreateClient(_factory);
        await RegisterAndConfirmAsync(second, "seconduser", "second@example.com");

        var response = await second.PostAsJsonAsync(
            "/api/connections",
            new CreateConnection(foreignFrom.Id, foreignTo.Id));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [SkippableFact]
    public async Task CreateConnection_WithDifferentParents_ShouldReturnBadRequest()
    {
        await RegisterAndConfirmAsync(_client);
        var (_, firstFrom, _) = await CreateSiblingRecordsAsync(_client);
        var (_, secondFrom, _) = await CreateSiblingRecordsAsync(_client);

        var response = await _client.PostAsJsonAsync(
            "/api/connections",
            new CreateConnection(firstFrom.Id, secondFrom.Id));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [SkippableFact]
    public async Task CreateConnection_WhenDuplicate_ShouldReturnConflict()
    {
        await RegisterAndConfirmAsync(_client);
        var (_, from, to) = await CreateSiblingRecordsAsync(_client);
        await CreateConnectionAsync(_client, from, to);

        var response = await _client.PostAsJsonAsync(
            "/api/connections",
            new CreateConnection(from.Id, to.Id));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [SkippableFact]
    public async Task CreateConnection_WithoutSession_ShouldReturnUnauthorized()
    {
        using var anonymous = CreateClient(_factory);

        var response = await anonymous.PostAsJsonAsync(
            "/api/connections",
            new CreateConnection(Guid.NewGuid().ToString(), Guid.NewGuid().ToString()));

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [SkippableFact]
    public async Task GetConnectionsFrom_ShouldReturnConnectionsLeavingRecord()
    {
        await RegisterAndConfirmAsync(_client);
        var parent = await CreateRecordAsync(_client, "parent");
        var first = await CreateRecordAsync(_client, "first", parent.Id);
        var second = await CreateRecordAsync(_client, "second", parent.Id);
        var third = await CreateRecordAsync(_client, "third", parent.Id);
        await CreateConnectionAsync(_client, first, second);
        await CreateConnectionAsync(_client, third, second);

        var fromFirst = await GetConnectionsFromAsync(_client, first.Id);
        var fromSecond = await GetConnectionsFromAsync(_client, second.Id);
        var fromThird = await GetConnectionsFromAsync(_client, third.Id);

        Assert.Equal(second.Id, Assert.Single(fromFirst).to);
        Assert.Empty(fromSecond);
        Assert.Equal(second.Id, Assert.Single(fromThird).to);
    }

    [SkippableFact]
    public async Task GetConnectionsTo_ShouldReturnConnectionsEnteringRecord()
    {
        await RegisterAndConfirmAsync(_client);
        var parent = await CreateRecordAsync(_client, "parent");
        var first = await CreateRecordAsync(_client, "first", parent.Id);
        var second = await CreateRecordAsync(_client, "second", parent.Id);
        var third = await CreateRecordAsync(_client, "third", parent.Id);
        await CreateConnectionAsync(_client, first, second);
        await CreateConnectionAsync(_client, third, second);

        var toSecond = await GetConnectionsToAsync(_client, second.Id);
        var toFirst = await GetConnectionsToAsync(_client, first.Id);

        Assert.Equal(2, toSecond.Count);
        Assert.Contains(toSecond, c => c.from == first.Id);
        Assert.Contains(toSecond, c => c.from == third.Id);
        Assert.Empty(toFirst);
    }

    [SkippableFact]
    public async Task GetConnectionsFrom_ForAnotherUsersRecord_ShouldReturnForbidden()
    {
        await RegisterAndConfirmAsync(_client, "firstuser", "first@example.com");
        var (_, foreignFrom, _) = await CreateSiblingRecordsAsync(_client);

        using var second = CreateClient(_factory);
        await RegisterAndConfirmAsync(second, "seconduser", "second@example.com");

        var response = await second.GetAsync($"/api/connections/from/{foreignFrom.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [SkippableFact]
    public async Task GetConnectionsFrom_ForMissingRecord_ShouldReturnNotFound()
    {
        await RegisterAndConfirmAsync(_client);

        var response = await _client.GetAsync($"/api/connections/from/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [SkippableFact]
    public async Task GetConnectionsTo_ForAnotherUsersRecord_ShouldReturnForbidden()
    {
        await RegisterAndConfirmAsync(_client, "firstuser", "first@example.com");
        var (_, _, foreignTo) = await CreateSiblingRecordsAsync(_client);

        using var second = CreateClient(_factory);
        await RegisterAndConfirmAsync(second, "seconduser", "second@example.com");

        var response = await second.GetAsync($"/api/connections/to/{foreignTo.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [SkippableFact]
    public async Task GetConnectionsTo_ForMissingRecord_ShouldReturnNotFound()
    {
        await RegisterAndConfirmAsync(_client);

        var response = await _client.GetAsync($"/api/connections/to/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [SkippableFact]
    public async Task GetConnectionsFrom_WithoutSession_ShouldReturnUnauthorized()
    {
        using var anonymous = CreateClient(_factory);

        var response = await anonymous.GetAsync($"/api/connections/from/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [SkippableFact]
    public async Task GetConnectionsTo_WithoutSession_ShouldReturnUnauthorized()
    {
        using var anonymous = CreateClient(_factory);

        var response = await anonymous.GetAsync($"/api/connections/to/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [SkippableFact]
    public async Task GetChildrenConnections_ShouldReturnConnectionsBetweenChildrenOnly()
    {
        await RegisterAndConfirmAsync(_client);
        var parent = await CreateRecordAsync(_client, "parent");
        var child1 = await CreateRecordAsync(_client, "child1", parent.Id);
        var child2 = await CreateRecordAsync(_client, "child2", parent.Id);
        var otherParent = await CreateRecordAsync(_client, "otherParent");
        var otherChild1 = await CreateRecordAsync(_client, "otherChild1", otherParent.Id);
        var otherChild2 = await CreateRecordAsync(_client, "otherChild2", otherParent.Id);

        var childConnection = await CreateConnectionAsync(_client, child1, child2);
        await CreateConnectionAsync(_client, otherChild1, otherChild2);
        await CreateConnectionAsync(_client, parent, otherParent);

        var response = await _client.GetAsync($"/api/connections/children-of/{parent.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var connections = await response.Content.ReadFromJsonAsync<List<PublicConnection>>();
        Assert.NotNull(connections);
        var single = Assert.Single(connections);
        Assert.Equal(childConnection.connectionId, single.connectionId);
        Assert.Equal(child1.Id, single.from);
        Assert.Equal(child2.Id, single.to);
    }

    [SkippableFact]
    public async Task GetChildrenConnections_WhenNoConnections_ShouldReturnEmptyList()
    {
        await RegisterAndConfirmAsync(_client);
        var parent = await CreateRecordAsync(_client, "parent");

        var response = await _client.GetAsync($"/api/connections/children-of/{parent.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var connections = await response.Content.ReadFromJsonAsync<List<PublicConnection>>();
        Assert.NotNull(connections);
        Assert.Empty(connections);
    }

    [SkippableFact]
    public async Task GetChildrenConnections_ForAnotherUsersParent_ShouldReturnForbidden()
    {
        await RegisterAndConfirmAsync(_client, "firstuser", "first@example.com");
        var foreignParent = await CreateRecordAsync(_client, "foreignParent");

        using var second = CreateClient(_factory);
        await RegisterAndConfirmAsync(second, "seconduser", "second@example.com");

        var response = await second.GetAsync($"/api/connections/children-of/{foreignParent.Id}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [SkippableFact]
    public async Task GetChildrenConnections_ForMissingParent_ShouldReturnNotFound()
    {
        await RegisterAndConfirmAsync(_client);

        var response = await _client.GetAsync($"/api/connections/children-of/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [SkippableFact]
    public async Task GetChildrenConnections_WithoutSession_ShouldReturnUnauthorized()
    {
        using var anonymous = CreateClient(_factory);

        var response = await anonymous.GetAsync($"/api/connections/children-of/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [SkippableFact]
    public async Task DeleteConnection_ShouldRemoveConnection()
    {
        await RegisterAndConfirmAsync(_client);
        var (_, from, to) = await CreateSiblingRecordsAsync(_client);
        var connection = await CreateConnectionAsync(_client, from, to);

        var response = await _client.DeleteAsync($"/api/connections/{connection.connectionId}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Empty(await GetConnectionsFromAsync(_client, from.Id));
    }

    [SkippableFact]
    public async Task DeleteConnection_ForAnotherUsersConnection_ShouldReturnForbidden()
    {
        await RegisterAndConfirmAsync(_client, "firstuser", "first@example.com");
        var (_, foreignFrom, foreignTo) = await CreateSiblingRecordsAsync(_client);
        var foreign = await CreateConnectionAsync(_client, foreignFrom, foreignTo);

        using var second = CreateClient(_factory);
        await RegisterAndConfirmAsync(second, "seconduser", "second@example.com");

        var response = await second.DeleteAsync($"/api/connections/{foreign.connectionId}");

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.True(await db.Connections.AnyAsync(c => c.Id == foreign.connectionId));
    }

    [SkippableFact]
    public async Task DeleteConnection_ForMissingConnection_ShouldReturnNotFound()
    {
        await RegisterAndConfirmAsync(_client);

        var response = await _client.DeleteAsync($"/api/connections/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [SkippableFact]
    public async Task DeleteConnection_WithoutSession_ShouldReturnUnauthorized()
    {
        using var anonymous = CreateClient(_factory);

        var response = await anonymous.DeleteAsync($"/api/connections/{Guid.NewGuid()}");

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
        string username = "connectionuser",
        string email = "connections@example.com")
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

    private static async Task<PublicRecord> CreateRecordAsync(
        HttpClient client,
        string name,
        string? parentId = null)
    {
        var response = await client.PostAsJsonAsync(
            "/api/records",
            new RecordRequest(name, parentId, null));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await ReadRecordAsync(response);
    }

    /// <summary>
    /// Creates a parent record with two child records, which can be connected to each other.
    /// </summary>
    private static async Task<(PublicRecord Parent, PublicRecord From, PublicRecord To)> CreateSiblingRecordsAsync(
        HttpClient client)
    {
        var parent = await CreateRecordAsync(client, "parent");
        var from = await CreateRecordAsync(client, "from", parent.Id);
        var to = await CreateRecordAsync(client, "to", parent.Id);
        return (parent, from, to);
    }

    private static async Task<PublicConnection> CreateConnectionAsync(
        HttpClient client,
        PublicRecord from,
        PublicRecord to)
    {
        var response = await client.PostAsJsonAsync(
            "/api/connections",
            new CreateConnection(from.Id, to.Id));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var connections = await GetConnectionsFromAsync(client, from.Id);
        return connections.Single(c => c.from == from.Id && c.to == to.Id);
    }

    private static async Task<List<PublicConnection>> GetConnectionsFromAsync(HttpClient client, string recordId)
    {
        var response = await client.GetAsync($"/api/connections/from/{recordId}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadConnectionsAsync(response);
    }

    private static async Task<List<PublicConnection>> GetConnectionsToAsync(HttpClient client, string recordId)
    {
        var response = await client.GetAsync($"/api/connections/to/{recordId}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await ReadConnectionsAsync(response);
    }

    private static async Task<PublicRecord> ReadRecordAsync(HttpResponseMessage response)
    {
        var record = await response.Content.ReadFromJsonAsync<PublicRecord>();
        Assert.NotNull(record);
        return record;
    }

    private static async Task<List<PublicConnection>> ReadConnectionsAsync(HttpResponseMessage response)
    {
        var connections = await response.Content.ReadFromJsonAsync<List<PublicConnection>>();
        Assert.NotNull(connections);
        return connections;
    }

    private sealed record RecordRequest(string Name, string? ParentId, string? Description);

    private sealed record RegisterRequest(string Username, string Email, string Password);

    private sealed record ConfirmRequest(string Code, bool RememberMe);
}
