namespace tm_graph_tests;

internal static class TestDatabaseProvider
{
    public static ITestDatabase CreateIntegrationDatabase() => new SqliteFileTestDatabase();
}
