using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using CCIScovery.Web.Data;
using CCIScovery.Web.Helpers;
using CCIScovery.Web.Models.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace CCIScovery.Web.Controllers;

[ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class LiveController(
    AppDbContext db,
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

    [AllowAnonymous]
    [HttpGet("/live/version")]
    [EnableRateLimiting("live-version")]
    public IActionResult Version()
    {
        var snapshot = BuildSnapshot();
        return Json(snapshot, JsonOptions);
    }

    [Authorize]
    [HttpGet("/live/notifications")]
    [EnableRateLimiting("live-version")]
    public async Task<IActionResult> Notifications(CancellationToken cancellationToken)
    {
        var userId = ResolveUserId();
        var cookieStamp = User.FindFirstValue(identityOptions.Value.ClaimsIdentity.SecurityStampClaimType);
        var isAuthenticated =
            User.Identity?.IsAuthenticated == true
            && !(userId is { } id && revocationTracker.IsStampRevoked(id, cookieStamp));
        if (!isAuthenticated || userId is not { } currentUserId)
        {
            return Unauthorized();
        }

        var role = ResolveRole();
        var version = liveUpdates.GetScopeVersion(role, currentUserId);
        var items = new List<NotificationItem>();
        var nowUtc = clock.GetUtcNow().UtcDateTime;

        try
        {
            if (string.Equals(role, AppRoles.Administrator, StringComparison.Ordinal))
            {
                var pendingOrgs = await db
                    .Organizations.AsNoTracking()
                    .Where(o => o.Status == OrganizationStatus.Pending)
                    .OrderByDescending(o => o.CreatedAtUtc)
                    .Take(8)
                    .Select(o => new
                    {
                        o.OrganizationId,
                        o.Name,
                        o.ShortCode,
                        o.CreatedAtUtc,
                    })
                    .ToListAsync(cancellationToken);

                foreach (var org in pendingOrgs)
                {
                    var orgIdText = org.OrganizationId.ToString(CultureInfo.InvariantCulture);
                    items.Add(
                        new NotificationItem(
                            $"admin-org-pending-{orgIdText}",
                            "warning",
                            "Organization awaiting approval",
                            $"{org.Name} ({org.ShortCode}) requested verification.",
                            "/Admin/Organizations",
                            AsUtc(org.CreatedAtUtc)
                        )
                    );
                }

                var pendingEvents = await db
                    .Events.AsNoTracking()
                    .Where(e => e.Status == EventStatus.PendingApproval)
                    .OrderByDescending(e => e.UpdatedAtUtc ?? e.CreatedAtUtc)
                    .Take(8)
                    .Select(e => new
                    {
                        e.EventId,
                        e.Title,
                        OrganizationShortCode = e.Organization.ShortCode,
                        TimestampUtc = e.UpdatedAtUtc ?? e.CreatedAtUtc,
                    })
                    .ToListAsync(cancellationToken);

                foreach (var evt in pendingEvents)
                {
                    var eventIdText = evt.EventId.ToString(CultureInfo.InvariantCulture);
                    items.Add(
                        new NotificationItem(
                            $"admin-evt-pending-{eventIdText}",
                            "info",
                            "Event awaiting approval",
                            $"{evt.Title} · {evt.OrganizationShortCode}",
                            $"/Admin/Events/Details/{eventIdText}?returnScope=pending",
                            AsUtc(evt.TimestampUtc)
                        )
                    );
                }
            }
            else if (string.Equals(role, AppRoles.Organization, StringComparison.Ordinal))
            {
                var orgId = await db
                    .Users.AsNoTracking()
                    .Where(u => u.Id == currentUserId)
                    .Select(u => u.OrganizationId)
                    .SingleOrDefaultAsync(cancellationToken);

                if (orgId is { } currentOrgId)
                {
                    var org = await db
                        .Organizations.AsNoTracking()
                        .Where(o => o.OrganizationId == currentOrgId)
                        .Select(o => new
                        {
                            o.OrganizationId,
                            o.Name,
                            o.ShortCode,
                            o.Status,
                            o.CreatedAtUtc,
                        })
                        .SingleOrDefaultAsync(cancellationToken);

                    if (org is not null)
                    {
                        var orgIdText = org.OrganizationId.ToString(CultureInfo.InvariantCulture);
                        var createdUtc = AsUtc(org.CreatedAtUtc);
                        var statusItem = org.Status switch
                        {
                            OrganizationStatus.Pending => new NotificationItem(
                                $"org-status-{orgIdText}-pending",
                                "warning",
                                "Waiting for admin approval",
                                "Your organization is under review. You'll be unlocked as soon as an admin approves it.",
                                "/Organizations/Manage",
                                createdUtc
                            ),
                            OrganizationStatus.Verified => new NotificationItem(
                                $"org-status-{orgIdText}-verified",
                                "success",
                                "Organization verified",
                                $"{org.Name} is live. Students can now view your profile and events.",
                                $"/Organizations/{orgIdText}",
                                createdUtc
                            ),
                            OrganizationStatus.Suspended => new NotificationItem(
                                $"org-status-{orgIdText}-suspended",
                                "error",
                                "Organization not approved",
                                "Your organization is currently suspended. Contact a CCIS administrator.",
                                "/Organizations/Manage",
                                createdUtc
                            ),
                            _ => null,
                        };

                        if (statusItem is not null)
                        {
                            items.Add(statusItem);
                        }
                    }

                    var moderatedEvents = await db
                        .Events.AsNoTracking()
                        .Where(e =>
                            e.OrganizationId == currentOrgId
                            && (e.Status == EventStatus.Approved || e.Status == EventStatus.Rejected)
                        )
                        .OrderByDescending(e => e.UpdatedAtUtc ?? e.CreatedAtUtc)
                        .Take(6)
                        .Select(e => new
                        {
                            e.EventId,
                            e.Title,
                            e.Status,
                            e.ReturnReason,
                            TimestampUtc = e.UpdatedAtUtc ?? e.CreatedAtUtc,
                        })
                        .ToListAsync(cancellationToken);

                    foreach (var evt in moderatedEvents)
                    {
                        var eventIdText = evt.EventId.ToString(CultureInfo.InvariantCulture);
                        var timestampUtc = AsUtc(evt.TimestampUtc);
                        var ticksText = timestampUtc.Ticks.ToString(CultureInfo.InvariantCulture);
                        if (evt.Status == EventStatus.Approved)
                        {
                            items.Add(
                                new NotificationItem(
                                    $"org-evt-{eventIdText}-approved-{ticksText}",
                                    "success",
                                    "Event approved",
                                    $"{evt.Title} is live for students.",
                                    $"/Organizations/Events/Participants/{eventIdText}",
                                    timestampUtc
                                )
                            );
                        }
                        else
                        {
                            var reasonPreview = string.IsNullOrWhiteSpace(evt.ReturnReason)
                                ? $"{evt.Title} was returned by an administrator."
                                : $"{evt.Title} was returned: {(evt.ReturnReason.Length > 120 ? $"{evt.ReturnReason[..117].TrimEnd()}..." : evt.ReturnReason)}";
                            items.Add(
                                new NotificationItem(
                                    $"org-evt-{eventIdText}-returned-{ticksText}",
                                    "warning",
                                    "Event returned for revision",
                                    reasonPreview,
                                    $"/Organizations/Events/Edit/{eventIdText}",
                                    timestampUtc
                                )
                            );
                        }
                    }

                    var activeEventRegs = await db
                        .Registrations.AsNoTracking()
                        .Where(r => r.Status == RegistrationStatus.Confirmed && r.Event.OrganizationId == currentOrgId)
                        .GroupBy(r => new { r.EventId, r.Event.Title })
                        .Select(g => new
                        {
                            g.Key.EventId,
                            g.Key.Title,
                            ConfirmedCount = g.Count(),
                            LatestRegisteredAtUtc = g.Max(r => r.RegisteredAtUtc),
                        })
                        .OrderByDescending(x => x.LatestRegisteredAtUtc)
                        .Take(5)
                        .ToListAsync(cancellationToken);

                    foreach (var evt in activeEventRegs)
                    {
                        var eventIdText = evt.EventId.ToString(CultureInfo.InvariantCulture);
                        var countText = evt.ConfirmedCount.ToString(CultureInfo.InvariantCulture);
                        var noun = evt.ConfirmedCount == 1 ? "attendee" : "attendees";
                        items.Add(
                            new NotificationItem(
                                $"org-reg-{eventIdText}-{countText}",
                                "info",
                                "Student registrations",
                                $"{evt.Title} has {countText} confirmed {noun}",
                                $"/Organizations/Events/Participants/{eventIdText}",
                                AsUtc(evt.LatestRegisteredAtUtc)
                            )
                        );
                    }
                }
            }
            else if (string.Equals(role, AppRoles.Student, StringComparison.Ordinal))
            {
                var upcomingRsvps = await db
                    .Registrations.AsNoTracking()
                    .Where(r =>
                        r.UserId == currentUserId
                        && r.Status == RegistrationStatus.Confirmed
                        && r.Event.Status == EventStatus.Approved
                        && r.Event.EndDateUtc >= nowUtc
                    )
                    .OrderByDescending(r => r.RegisteredAtUtc)
                    .Take(5)
                    .Select(r => new
                    {
                        r.RegistrationId,
                        EventTitle = r.Event.Title,
                        r.RegisteredAtUtc,
                    })
                    .ToListAsync(cancellationToken);

                foreach (var rsvp in upcomingRsvps)
                {
                    var regIdText = rsvp.RegistrationId.ToString(CultureInfo.InvariantCulture);
                    items.Add(
                        new NotificationItem(
                            $"stu-rsvp-{regIdText}",
                            "success",
                            "RSVP confirmed",
                            $"{rsvp.EventTitle} — your QR pass is ready.",
                            $"/Attendance/Ticket/{regIdText}",
                            AsUtc(rsvp.RegisteredAtUtc)
                        )
                    );
                }

                var checkIns = await db
                    .Registrations.AsNoTracking()
                    .Where(r => r.UserId == currentUserId && r.AttendanceStatus == AttendanceStatus.Present)
                    .OrderByDescending(r => r.CheckedInAtUtc ?? r.RegisteredAtUtc)
                    .Take(4)
                    .Select(r => new
                    {
                        r.RegistrationId,
                        EventTitle = r.Event.Title,
                        TimestampUtc = r.CheckedInAtUtc ?? r.RegisteredAtUtc,
                    })
                    .ToListAsync(cancellationToken);

                foreach (var checkIn in checkIns)
                {
                    var regIdText = checkIn.RegistrationId.ToString(CultureInfo.InvariantCulture);
                    items.Add(
                        new NotificationItem(
                            $"stu-checkin-{regIdText}",
                            "success",
                            "Attendance checked in",
                            $"You were marked present at {checkIn.EventTitle}.",
                            "/Registrations/Mine",
                            AsUtc(checkIn.TimestampUtc)
                        )
                    );
                }

                var newEvents = await db
                    .Events.AsNoTracking()
                    .Where(e => e.Status == EventStatus.Approved && e.EndDateUtc >= nowUtc)
                    .OrderByDescending(e => e.UpdatedAtUtc ?? e.CreatedAtUtc)
                    .Take(6)
                    .Select(e => new
                    {
                        e.EventId,
                        e.Title,
                        OrganizationShortCode = e.Organization.ShortCode,
                        TimestampUtc = e.UpdatedAtUtc ?? e.CreatedAtUtc,
                    })
                    .ToListAsync(cancellationToken);

                foreach (var evt in newEvents)
                {
                    var eventIdText = evt.EventId.ToString(CultureInfo.InvariantCulture);
                    items.Add(
                        new NotificationItem(
                            $"stu-evt-{eventIdText}",
                            "info",
                            "New event published",
                            $"{evt.Title} · {evt.OrganizationShortCode}",
                            $"/Events/Details/{eventIdText}",
                            AsUtc(evt.TimestampUtc)
                        )
                    );
                }
            }

            var ordered = items.OrderByDescending(i => i.TimestampUtc).Take(15).ToList();
            return Json(new NotificationFeedResponse(version, role, ordered), JsonOptions);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Client navigated away mid-request; do not surface as an HTTP 500 error.
            return new EmptyResult();
        }
    }

    [AllowAnonymous]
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

    private static DateTime AsUtc(DateTime value) =>
        value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);

    private sealed record LiveSnapshot(long Version, bool Authenticated, string Role);

    private sealed record NotificationItem(
        string Id,
        string Kind,
        string Title,
        string Message,
        string Href,
        DateTime TimestampUtc
    );

    private sealed record NotificationFeedResponse(long Version, string Role, IReadOnlyList<NotificationItem> Items);
}
