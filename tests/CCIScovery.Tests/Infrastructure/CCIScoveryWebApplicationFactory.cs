using CCIScovery.Web.Data;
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
    private readonly IReadOnlyDictionary<string, string?>? _configOverrides;
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    /// <summary>Per-factory poster upload directory, deleted on dispose so tests never write into wwwroot.</summary>
    public string PosterDirectory { get; } =
        Path.Combine(Path.GetTempPath(), "cciscovery-tests", "posters", Guid.NewGuid().ToString("N"));

    static CCIScoveryWebApplicationFactory()
    {
        // Prevent parallel WebApplicationFactory hosts from exhausting Linux inotify limits (default 128 on Ubuntu CI).
        Environment.SetEnvironmentVariable("DOTNET_HOSTBUILDER__RELOADCONFIGONCHANGE", "false");
        Environment.SetEnvironmentVariable("DOTNET_USE_POLLING_FILE_WATCHER", "true");
    }

    public CCIScoveryWebApplicationFactory()
        : this(seedDemoData: true, configOverrides: null) { }

    private CCIScoveryWebApplicationFactory(bool seedDemoData, IReadOnlyDictionary<string, string?>? configOverrides)
    {
        _seedDemoData = seedDemoData;
        _configOverrides = configOverrides;
    }

    public static CCIScoveryWebApplicationFactory CreateUnseeded() => new(seedDemoData: false, configOverrides: null);

    public static CCIScoveryWebApplicationFactory CreateWithConfiguration(
        IReadOnlyDictionary<string, string?> overrides
    ) => new(seedDemoData: false, configOverrides: overrides);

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
            {
                foreach (var fileSource in configuration.Sources.OfType<FileConfigurationSource>())
                {
                    fileSource.ReloadOnChange = false;
                }

                var settings = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Logging:DisableFileSink"] = "true",
                    ["Database:AutoMigrate"] = "true",
                    ["Database:SeedDemoData"] = _seedDemoData.ToString(),
                    ["Uploads:PosterDirectory"] = PosterDirectory,
                    ["Uploads:ProfileDirectory"] = Path.Combine(PosterDirectory, "profiles"),
                };

                if (_configOverrides is not null)
                {
                    foreach (var pair in _configOverrides)
                    {
                        settings[pair.Key] = pair.Value;
                    }
                }

                configuration.AddInMemoryCollection(settings);
            }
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
            try
            {
                if (Directory.Exists(PosterDirectory))
                {
                    Directory.Delete(PosterDirectory, recursive: true);
                }
            }
            catch (IOException)
            {
                // A locked temp file must not fail the test run.
            }
            catch (UnauthorizedAccessException)
            {
                // Same as above.
            }
        }
    }
}
