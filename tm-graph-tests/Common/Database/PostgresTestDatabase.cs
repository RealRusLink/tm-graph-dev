using Npgsql;

namespace tm_graph_tests;

internal sealed class PostgresTestDatabase : ITestDatabase
{
    private const string DefaultAdminConnectionString =
        "Host=localhost;Port=5432;Database=postgres;Username=tm_graph;Password=tm_graph";

    private readonly string _databaseName = $"tm_graph_tests_{Guid.NewGuid():N}";
    private bool _created;
    private bool _dropped;

    internal static string AdminConnectionString =>
        Environment.GetEnvironmentVariable("TM_GRAPH_TEST_POSTGRES") ?? DefaultAdminConnectionString;

    public string ConnectionString => new NpgsqlConnectionStringBuilder(AdminConnectionString)
    {
        Database = _databaseName,
        Pooling = false
    }.ToString();

    public async Task InitializeAsync()
    {
        await using var connection = new NpgsqlConnection(AdminConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = $"CREATE DATABASE \"{_databaseName}\"";
        await command.ExecuteNonQueryAsync();
        _created = true;
    }

    public async ValueTask DisposeAsync()
    {
        if (!_created || _dropped)
        {
            return;
        }

        _dropped = true;

        await using var connection = new NpgsqlConnection(AdminConnectionString);
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = $"DROP DATABASE IF EXISTS \"{_databaseName}\" WITH (FORCE)";
        await command.ExecuteNonQueryAsync();
    }

    public void Dispose() => DisposeAsync().AsTask().GetAwaiter().GetResult();
}
