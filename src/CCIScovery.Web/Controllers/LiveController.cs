using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CCIScovery.Web.Helpers;
using CCIScovery.Web.Models.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;

namespace CCIScovery.Web.Controllers;

[AllowAnonymous]
[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class LiveController(
    LiveUpdateTracker liveUpdates,
    RoleRevocationTracker revocationTracker,
    IOptions<IdentityOptions> identityOptions,
    TimeProvider clock,
    IHostApplicationLifetime lifetime
) : Controller
{
    private static readonly TimeSpan HeartbeatInterval = TimeSpan.FromSeconds(25);
    private static readonly TimeSpan MaxStreamLifetime = TimeSpan.FromMinutes(10);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [HttpGet("/live/version")]
    [EnableRateLimiting("live-version")]
    public IActionResult Version()
    {
        var snapshot = BuildSnapshot();
        return Json(snapshot, JsonOptions);
    }

    [HttpGet("/live/stream")]
    [EnableRateLimiting("live-stream")]
    public async Task Stream(CancellationToken cancellationToken)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken,
            lifetime.ApplicationStopping
        );
        var ct = linked.Token;

        Response.StatusCode = StatusCodes.Status200OK;
        Response.ContentType = "text/event-stream; charset=utf-8";
        Response.Headers.CacheControl = "no-cache, no-store";
        Response.Headers["X-Accel-Buffering"] = "no";

        var streamDeadline = clock.GetUtcNow() + MaxStreamLifetime;

        try
        {
            var initial = BuildSnapshot();
            await WriteEventAsync(initial, ct);

            var lastVersion = initial.Version;
            var lastAuthenticated = initial.Authenticated;
            var lastRole = initial.Role;

            while (!ct.IsCancellationRequested && clock.GetUtcNow() < streamDeadline)
            {
                var remaining = streamDeadline - clock.GetUtcNow();
                var waitTimeout = remaining < HeartbeatInterval ? remaining : HeartbeatInterval;
                if (waitTimeout <= TimeSpan.Zero)
                {
                    break;
                }

                var changed = await liveUpdates.WaitForChangeAsync(
                    lastVersion,
                    lastRole,
                    lastAuthenticated ? ResolveUserId() : null,
                    waitTimeout,
                    ct
                );

                var current = BuildSnapshot();
                if (
                    changed
                    || current.Version != lastVersion
                    || current.Authenticated != lastAuthenticated
                    || !string.Equals(current.Role, lastRole, StringComparison.Ordinal)
                )
                {
                    var wasAuthenticated = lastAuthenticated;
                    lastVersion = current.Version;
                    lastAuthenticated = current.Authenticated;
                    lastRole = current.Role;
                    await WriteEventAsync(current, ct);

                    if (wasAuthenticated && !current.Authenticated)
                    {
                        break;
                    }
                }
                else
                {
                    await Response.WriteAsync(": ping\n\n", ct);
                    await Response.Body.FlushAsync(ct);
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Normal client disconnect or application shutdown.
        }
    }

    private LiveSnapshot BuildSnapshot()
    {
        var userId = ResolveUserId();
        var cookieStamp = User.FindFirstValue(identityOptions.Value.ClaimsIdentity.SecurityStampClaimType);
        var isAuthenticated =
            User.Identity?.IsAuthenticated == true
            && !(userId is { } id && revocationTracker.IsStampRevoked(id, cookieStamp));
        var role = isAuthenticated ? ResolveRole() : string.Empty;
        var version = liveUpdates.GetScopeVersion(role, isAuthenticated ? userId : null);
        return new LiveSnapshot(version, isAuthenticated, role);
    }

    private int? ResolveUserId() =>
        int.TryParse(
            User.FindFirstValue(ClaimTypes.NameIdentifier),
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var id
        )
            ? id
            : null;

    private string ResolveRole()
    {
        if (User.IsInRole(AppRoles.Administrator))
        {
            return AppRoles.Administrator;
        }

        if (User.IsInRole(AppRoles.Organization))
        {
            return AppRoles.Organization;
        }

        if (User.IsInRole(AppRoles.Student))
        {
            return AppRoles.Student;
        }

        return string.Empty;
    }

    private async Task WriteEventAsync(LiveSnapshot snapshot, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Serialize(snapshot, JsonOptions);
        await Response.WriteAsync($"data: {payload}\n\n", cancellationToken);
        await Response.Body.FlushAsync(cancellationToken);
    }

    private sealed record LiveSnapshot(long Version, bool Authenticated, string Role);
}
