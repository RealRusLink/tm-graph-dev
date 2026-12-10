using Microsoft.Data.Sqlite;

namespace tm_graph_tests;

internal sealed class SqliteFileTestDatabase : ITestDatabase
{
    private readonly string _databasePath =
        Path.Combine(Path.GetTempPath(), $"tm-graph-tests-{Guid.NewGuid():N}.db");

    public string ConnectionString => new SqliteConnectionStringBuilder
    {
        DataSource = _databasePath,
        Pooling = false
    }.ToString();

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (File.Exists(_databasePath))
        {
            File.Delete(_databasePath);
        }
    }

    public ValueTask DisposeAsync()
    {
        Dispose();
        return ValueTask.CompletedTask;
    }
}
