using CCIScovery.Web.Infrastructure.Data.Seed;
using CCIScovery.Web.Infrastructure.Options;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CCIScovery.Web.Infrastructure.Data;

/// <summary>
/// Runs once when the host starts. SQL Server uses real migrations; any other provider (the in-memory SQLite test host)
/// builds its schema from the model. Required RBAC roles are always ensured when the database is reachable;
/// demo seeding is refused in Production.
/// </summary>
public sealed partial class DatabaseInitializer(
    IServiceProvider services,
    IOptions<DatabaseOptions> options,
    IHostEnvironment environment,
    ILogger<DatabaseInitializer> logger
) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;

        if (settings.AutoMigrate)
        {
            using var scope = services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            if (db.Database.IsSqlServer())
            {
                LogApplyingMigrations(logger);
                await db.Database.MigrateAsync(cancellationToken);
            }
            else
            {
                await db.Database.EnsureCreatedAsync(cancellationToken);
            }
        }

        // Public registration depends on Student/Organization/Administrator roles even when demo seeding is off.
        await DemoDataSeeder.EnsureRolesAsync(services, cancellationToken);

        if (settings.SeedDemoData)
        {
            if (environment.IsProduction())
            {
                LogSeedIgnoredInProduction(logger);
                return;
            }

            LogSeedingDemoData(logger);
            await DemoDataSeeder.SeedAsync(services, cancellationToken);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(Level = LogLevel.Information, Message = "Applying EF Core migrations")]
    private static partial void LogApplyingMigrations(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Database:SeedDemoData is ignored in Production")]
    private static partial void LogSeedIgnoredInProduction(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Seeding demo data")]
    private static partial void LogSeedingDemoData(ILogger logger);
}
