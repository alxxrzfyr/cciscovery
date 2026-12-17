using CCIScovery.Web.Helpers;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CCIScovery.Web.Data;

/// <summary>
/// Runs once when the host starts. SQL Server uses real migrations; any other provider (the in-memory SQLite test host)
/// builds its schema from the model. Required RBAC roles are always ensured when the database is reachable;
/// demo seeding is refused outside Development and Testing.
/// </summary>
public sealed partial class DatabaseInitializer(
    IServiceProvider services,
    IOptions<DatabaseOptions> options,
    IHostEnvironment environment,
    ILogger<DatabaseInitializer> logger
) : IHostedService
{
    private const int MaxSqlStartupAttempts = 3;
    private static readonly TimeSpan SqlStartupRetryDelay = TimeSpan.FromSeconds(5);

    public async Task StartAsync(CancellationToken cancellationToken)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await InitializeAsync(cancellationToken);
                return;
            }
            catch (SqlException ex) when (attempt < MaxSqlStartupAttempts && !cancellationToken.IsCancellationRequested)
            {
                // Azure SQL Free Serverless can take 30-60s to wake from auto-pause on cold start.
                LogSqlStartupRetry(logger, attempt, MaxSqlStartupAttempts, ex.Number, ex);
                await Task.Delay(SqlStartupRetryDelay, cancellationToken);
            }
        }
    }

    private async Task InitializeAsync(CancellationToken cancellationToken)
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

        if (settings.SeedOrganizations)
        {
            LogSeedingOrganizations(logger);
            await DemoDataSeeder.EnsureOrganizationsAsync(services, cancellationToken);
        }

        var hasEmail = !string.IsNullOrWhiteSpace(settings.BootstrapAdminEmail);
        var hasPassword = !string.IsNullOrWhiteSpace(settings.BootstrapAdminPassword);
        if (hasEmail && hasPassword)
        {
            LogBootstrappingAdmin(logger);
            await DemoDataSeeder.EnsureBootstrapAdminAsync(
                services,
                settings.BootstrapAdminEmail!,
                settings.BootstrapAdminPassword!,
                settings.BootstrapAdminFullName,
                cancellationToken
            );
        }
        else if (hasEmail || hasPassword)
        {
            LogBootstrapAdminIncomplete(logger);
        }

        if (settings.SeedDemoData)
        {
            if (!environment.IsDevelopment() && !environment.IsEnvironment("Testing"))
            {
                LogSeedIgnoredOutsideDevAndTesting(logger);
            }
            else
            {
                LogSeedingDemoData(logger);
                await DemoDataSeeder.SeedAsync(services, cancellationToken);
            }
        }

        if (settings.SeedSampleEvents)
        {
            LogSeedingSampleEvents(logger);
            await DemoDataSeeder.EnsureSampleEventsAsync(services, cancellationToken);
        }
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "SQL Server startup attempt {Attempt}/{MaxAttempts} failed (SQL error {ErrorNumber}); retrying while database wakes up"
    )]
    private static partial void LogSqlStartupRetry(
        ILogger logger,
        int attempt,
        int maxAttempts,
        int errorNumber,
        Exception ex
    );

    [LoggerMessage(Level = LogLevel.Information, Message = "Applying EF Core migrations")]
    private static partial void LogApplyingMigrations(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Ensuring canonical CCIS organizations exist")]
    private static partial void LogSeedingOrganizations(ILogger logger);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Ensuring configured bootstrap administrator account exists"
    )]
    private static partial void LogBootstrappingAdmin(ILogger logger);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Database:BootstrapAdminEmail and Database:BootstrapAdminPassword must both be set; skipping bootstrap administrator creation"
    )]
    private static partial void LogBootstrapAdminIncomplete(ILogger logger);

    [LoggerMessage(
        Level = LogLevel.Warning,
        Message = "Database:SeedDemoData is ignored outside Development and Testing"
    )]
    private static partial void LogSeedIgnoredOutsideDevAndTesting(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Ensuring sample showcase events exist")]
    private static partial void LogSeedingSampleEvents(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Seeding demo data")]
    private static partial void LogSeedingDemoData(ILogger logger);
}
