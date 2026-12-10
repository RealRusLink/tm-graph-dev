using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity.UI.Services;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using tm_graph.Services;
using tm_graph_src.Controllers;

namespace tm_graph_tests;

internal sealed class AppApiFactory : WebApplicationFactory<AuthController>, IAsyncLifetime
{
    private readonly ITestDatabase _database;

    public AppApiFactory(ITestDatabase? database = null)
    {
        _database = database ?? TestDatabaseProvider.CreateIntegrationDatabase();
    }

    public FakeEmailSender Email { get; } = new();

    public Task InitializeAsync()
    {
        Skip.IfNot(PostgresAvailability.IsAvailable, PostgresAvailability.FailureReason);
        return _database.InitializeAsync();
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        await _database.DisposeAsync();
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Db:ConnectionString"] = _database.ConnectionString,
                ["Email:SmtpServer"] = "localhost",
                ["Email:Port"] = "25",
                ["Email:Address"] = "no-reply@example.com",
                ["Email:Password"] = "test-password",
                ["Email:FromName"] = "App",
                ["Email:SecureSocketOption"] = "None",
                ["EmailVerificationCode:TtlSeconds"] = "300",
                ["EmailVerificationCode:EmailSubject"] = "Verification code",
                ["EmailVerificationCode:EmailBodyTemplate"] = "Your code is {code}",
                ["Session:ShortLifetime"] = "02:00:00",
                ["Session:LongLifetime"] = "30.00:00:00"
            });
        });

        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IEmailSender>();
            services.AddSingleton<IEmailSender>(Email);
            _database.ConfigureServices(services);
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _database.Dispose();
        }
    }
}
