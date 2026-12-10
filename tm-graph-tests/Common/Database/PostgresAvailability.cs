using Npgsql;

namespace tm_graph_tests;

internal static class PostgresAvailability
{
    private static readonly Lazy<string?> Probe = new(ProbeCore);

    public static bool IsAvailable => Probe.Value is null;

    public static string FailureReason => Probe.Value ?? string.Empty;

    private static string? ProbeCore()
    {
        var connectionString = PostgresTestDatabase.AdminConnectionString;

        try
        {
            var builder = new NpgsqlConnectionStringBuilder(connectionString) { Timeout = 3 };
            using var connection = new NpgsqlConnection(builder.ConnectionString);
            connection.Open();
            return null;
        }
        catch (Exception exception)
        {
            var reason =
                $"PostgreSQL test server is not available at {Target(connectionString)}: {exception.Message}";

            Console.WriteLine($"[tm-graph-tests] {reason}");
            Console.WriteLine(
                "[tm-graph-tests] Integration tests are skipped. Start PostgreSQL (docker compose up -d postgres) and rerun.");

            return reason;
        }
    }

    private static string Target(string connectionString)
    {
        try
        {
            var builder = new NpgsqlConnectionStringBuilder(connectionString);
            return $"{builder.Host}:{builder.Port}";
        }
        catch
        {
            return "the configured server";
        }
    }
}

