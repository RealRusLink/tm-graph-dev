using Microsoft.Extensions.DependencyInjection;

namespace tm_graph_tests;

/// <summary>
/// Abstracts provisioning and teardown of an isolated database for integration tests.
/// Swap the implementation in <see cref="TestDatabaseProvider"/> when migrating to PostgreSQL.
/// </summary>
internal interface ITestDatabase : IAsyncDisposable, IDisposable
{
    string ConnectionString { get; }

    Task InitializeAsync() => Task.CompletedTask;

    void ConfigureServices(IServiceCollection services) { }
}
