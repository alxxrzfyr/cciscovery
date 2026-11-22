using CCIScovery.Web.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace CCIScovery.Tests.Infrastructure;

/// <summary>
/// Boots the real application host against in-memory SQLite with foreign keys enforced, so unique indexes and
/// relationships are enforced by an actual relational engine. Each test class gets its own seeded database.
/// </summary>
public sealed class CCIScoveryWebApplicationFactory : WebApplicationFactory<Program>
{
    private readonly bool _seedDemoData;
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public CCIScoveryWebApplicationFactory()
        : this(seedDemoData: true) { }

    private CCIScoveryWebApplicationFactory(bool seedDemoData) => _seedDemoData = seedDemoData;

    public static CCIScoveryWebApplicationFactory CreateUnseeded() => new(seedDemoData: false);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        _connection.Open();
        using (var command = _connection.CreateCommand())
        {
            command.CommandText = "PRAGMA foreign_keys = ON;";
            command.ExecuteNonQuery();
        }

        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration(
            (_, configuration) =>
                configuration.AddInMemoryCollection(
                    new Dictionary<string, string?>
                    {
                        ["Logging:DisableFileSink"] = "true",
                        ["Database:AutoMigrate"] = "true",
                        ["Database:SeedDemoData"] = _seedDemoData.ToString(),
                    }
                )
        );
        builder.ConfigureServices(services =>
            services.AddDbContext<AppDbContext>(options => options.UseSqlite(_connection))
        );
    }

    public HttpClient CreateNoRedirectClient() =>
        CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _connection.Dispose();
        }
    }
}
