using Microsoft.AspNetCore.OutputCaching;
using Microsoft.Extensions.Primitives;

namespace CCIScovery.Web.Helpers;

/// <summary>
/// Caches public anonymous GET/HEAD responses for 30 seconds varying by query string and Host header.
/// Bypasses cache whenever the request is authenticated or carries an auth cookie.
/// </summary>
public sealed class AnonymousPublicOutputCachePolicy : IOutputCachePolicy
{
    private static readonly TimeSpan Duration = TimeSpan.FromSeconds(30);

    public ValueTask CacheRequestAsync(OutputCacheContext context, CancellationToken cancellation)
    {
        var request = context.HttpContext.Request;
        var isCacheableMethod = HttpMethods.IsGet(request.Method) || HttpMethods.IsHead(request.Method);
        var isAuthenticated = context.HttpContext.User.Identity?.IsAuthenticated == true;
        var hasAuthCookie =
            request.Cookies.ContainsKey(".CCIScovery.Auth") || request.Cookies.ContainsKey("__Host-CCIScovery.Auth");

        var hasTempDataCookie = request.Cookies.ContainsKey(".AspNetCore.Mvc.CookieTempDataProvider");

        var attempt = isCacheableMethod && !isAuthenticated && !hasAuthCookie && !hasTempDataCookie;
        context.EnableOutputCaching = attempt;
        context.AllowCacheLookup = attempt;
        context.AllowCacheStorage = attempt;
        context.AllowLocking = true;
        context.ResponseExpirationTimeSpan = Duration;
        context.CacheVaryByRules.QueryKeys = "*";
        context.CacheVaryByRules.HeaderNames = new StringValues("Host");
        context.Tags.Add(CacheKeys.PublicEventsTag);
        return ValueTask.CompletedTask;
    }

    public ValueTask ServeFromCacheAsync(OutputCacheContext context, CancellationToken cancellation) =>
        ValueTask.CompletedTask;

    public ValueTask ServeResponseAsync(OutputCacheContext context, CancellationToken cancellation)
    {
        var response = context.HttpContext.Response;
        if (response.StatusCode != StatusCodes.Status200OK)
        {
            context.AllowCacheStorage = false;
            return ValueTask.CompletedTask;
        }

        if (
            response.Headers.SetCookie.Any(c =>
                c is not null
                && (
                    c.Contains(".CCIScovery.Auth=", StringComparison.Ordinal)
                    || c.Contains("__Host-CCIScovery.Auth=", StringComparison.Ordinal)
                )
            )
        )
        {
            context.AllowCacheStorage = false;
            return ValueTask.CompletedTask;
        }

        // CookieTempDataProvider emits an empty expiry cookie on GET even when no TempData was written;
        // strip that no-op header (only if headers haven't been flushed yet) so anonymous public pages can be cached cleanly.
        if (
            !response.HasStarted
            && !context.HttpContext.Request.Cookies.ContainsKey(".AspNetCore.Mvc.CookieTempDataProvider")
        )
        {
            var remaining = response
                .Headers.SetCookie.Where(c =>
                    c is not null && !c.StartsWith(".AspNetCore.Mvc.CookieTempDataProvider=;", StringComparison.Ordinal)
                )
                .ToArray();
            if (remaining.Length == 0)
            {
                response.Headers.Remove("Set-Cookie");
            }
        }

        if (response.Headers.SetCookie.Count > 0)
        {
            context.AllowCacheStorage = false;
        }

        return ValueTask.CompletedTask;
    }
}
