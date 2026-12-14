using CCIScovery.Web.Data;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace CCIScovery.Web.Helpers;

/// <summary>
/// Caches the database connectivity probe for 10 seconds so unauthenticated /health polling
/// cannot exhaust the SQL Server connection pool.
/// </summary>
public sealed class CachedDatabaseHealthCheck(IServiceScopeFactory scopeFactory, IMemoryCache cache) : IHealthCheck
{
    private const string CacheKey = "health:db-connectivity";
    private static readonly TimeSpan CacheDuration = TimeSpan.FromSeconds(10);

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default
    )
    {
        if (cache.TryGetValue(CacheKey, out bool cachedHealthy))
        {
            return cachedHealthy
                ? HealthCheckResult.Healthy("Database reachable (cached).")
                : HealthCheckResult.Unhealthy("Database unreachable (cached).");
        }

        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        bool healthy;
        try
        {
            healthy = await db.Database.CanConnectAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch
        {
            healthy = false;
        }

        cache.Set(CacheKey, healthy, CacheDuration);
        return healthy ? HealthCheckResult.Healthy() : HealthCheckResult.Unhealthy("Database unreachable.");
    }
}
