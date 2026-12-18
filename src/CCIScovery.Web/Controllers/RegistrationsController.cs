using System.Data;
using System.Globalization;
using CCIScovery.Web.Data;
using CCIScovery.Web.Helpers;
using CCIScovery.Web.Models;
using CCIScovery.Web.Models.Enums;
using CCIScovery.Web.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace CCIScovery.Web.Controllers;

[Authorize(Policy = AppPolicies.RequireStudent)]
public sealed class RegistrationsController(
    AppDbContext db,
    UserManager<ApplicationUser> users,
    TimeProvider clock,
    LiveUpdateTracker liveUpdates,
    IOutputCacheStore outputCache
) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Mine(int page, CancellationToken cancellationToken)
    {
        if (!int.TryParse(users.GetUserId(User), NumberStyles.Integer, CultureInfo.InvariantCulture, out var userId))
        {
            return Challenge();
        }

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var query = db
            .Registrations.AsNoTracking()
            .Where(r => r.UserId == userId && r.Event.Status == EventStatus.Approved);
        var count = await query.CountAsync(cancellationToken);
        var totalPages = Math.Max(1, (int)Math.Ceiling(count / (double)EventsController.PageSize));
        page = Math.Clamp(page, 1, totalPages);
        var registrations =
            count == 0
                ? []
                : await query
                    .OrderBy(r => r.Event.EndDateUtc < nowUtc ? 1 : 0)
                    .ThenBy(r => r.Event.StartDateUtc)
                    .ThenBy(r => r.RegistrationId)
                    .Skip((page - 1) * EventsController.PageSize)
                    .Take(EventsController.PageSize)
                    .Select(r => new StudentRegistrationItemViewModel(
                        r.RegistrationId,
                        r.EventId,
                        r.Event.Title,
                        r.Event.Organization.ShortCode,
                        r.Event.StartDateUtc,
                        r.Event.EndDateUtc,
                        r.Event.Venue,
                        r.Status,
                        r.AttendanceStatus,
                        r.Event.PosterPath
                    ))
                    .ToListAsync(cancellationToken);

        ViewData["Page"] = page;
        ViewData["TotalPages"] = totalPages;
        return View(new MyRegistrationsViewModel { Registrations = registrations });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("registration-write")]
    public async Task<IActionResult> Create(int eventId, string? returnUrl, CancellationToken cancellationToken)
    {
        if (!int.TryParse(users.GetUserId(User), NumberStyles.Integer, CultureInfo.InvariantCulture, out var userId))
        {
            return Challenge();
        }

        CreateOutcome outcome;
        try
        {
            outcome = await db
                .Database.CreateExecutionStrategy()
                .ExecuteAsync(async () =>
                {
                    db.ChangeTracker.Clear();
                    var isSqlServer = db.Database.IsSqlServer();
                    await using var transaction = await db.Database.BeginTransactionAsync(
                        isSqlServer ? IsolationLevel.ReadCommitted : IsolationLevel.Serializable,
                        cancellationToken
                    );
                    if (isSqlServer)
                    {
                        // Lock only the target Event row instead of range-locking the Registrations table.
                        await db.Database.ExecuteSqlInterpolatedAsync(
                            $"SELECT 1 FROM Events WITH (UPDLOCK, HOLDLOCK) WHERE EventId = {eventId}",
                            cancellationToken
                        );
                    }
                    var evt = await db
                        .Events.AsNoTracking()
                        .Where(e =>
                            e.EventId == eventId
                            && e.Status == EventStatus.Approved
                            && e.Organization.Status != OrganizationStatus.Suspended
                        )
                        .Select(e => new
                        {
                            e.Status,
                            e.RegistrationDeadlineUtc,
                            e.Capacity,
                            Confirmed = e.Registrations.Count(r => r.Status == RegistrationStatus.Confirmed),
                        })
                        .SingleOrDefaultAsync(cancellationToken);

                    if (evt is null)
                    {
                        return CreateOutcome.NotFound;
                    }

                    var registration = await db.Registrations.SingleOrDefaultAsync(
                        r => r.EventId == eventId && r.UserId == userId,
                        cancellationToken
                    );
                    if (registration?.Status == RegistrationStatus.Confirmed)
                    {
                        return CreateOutcome.AlreadyRegistered;
                    }

                    var now = clock.GetUtcNow().UtcDateTime;
                    if (
                        !EventCapacityCalculator.IsRegistrationOpen(
                            evt.Status,
                            evt.RegistrationDeadlineUtc,
                            evt.Capacity,
                            evt.Confirmed,
                            now
                        )
                    )
                    {
                        return CreateOutcome.ClosedOrFull;
                    }

                    if (registration is null)
                    {
                        registration = new Registration { EventId = eventId, UserId = userId };
                        db.Registrations.Add(registration);
                    }

                    registration.Status = RegistrationStatus.Confirmed;
                    registration.AttendanceStatus = AttendanceStatus.Pending;
                    registration.CheckedInAtUtc = null;
                    registration.RegisteredAtUtc = now;
                    registration.CheckInToken = await GenerateUniqueCheckInTokenAsync(cancellationToken);
                    await db.SaveChangesAsync(cancellationToken);
                    await transaction.CommitAsync(cancellationToken);
                    return CreateOutcome.Confirmed;
                });
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            var confirmed = await db
                .Registrations.AsNoTracking()
                .AnyAsync(
                    r => r.EventId == eventId && r.UserId == userId && r.Status == RegistrationStatus.Confirmed,
                    cancellationToken
                );
            var availability = await db
                .Events.AsNoTracking()
                .Where(e => e.EventId == eventId && e.Organization.Status != OrganizationStatus.Suspended)
                .Select(e => new
                {
                    e.Status,
                    e.RegistrationDeadlineUtc,
                    e.Capacity,
                    Confirmed = e.Registrations.Count(r => r.Status == RegistrationStatus.Confirmed),
                })
                .SingleOrDefaultAsync(cancellationToken);
            var open =
                availability is not null
                && EventCapacityCalculator.IsRegistrationOpen(
                    availability.Status,
                    availability.RegistrationDeadlineUtc,
                    availability.Capacity,
                    availability.Confirmed,
                    clock.GetUtcNow().UtcDateTime
                );
            TempData["ErrorMessage"] =
                confirmed ? "You are already registered for this event."
                : !open ? "Registration is closed or the event is full."
                : "Registration could not be completed. Please try again.";
            return CreateRedirect(eventId, returnUrl);
        }

        switch (outcome)
        {
            case CreateOutcome.NotFound:
                return NotFound();
            case CreateOutcome.AlreadyRegistered:
                TempData["ErrorMessage"] = "You are already registered for this event.";
                return CreateRedirect(eventId, returnUrl);
            case CreateOutcome.ClosedOrFull:
                TempData["ErrorMessage"] = "Registration is closed or the event is full.";
                return CreateRedirect(eventId, returnUrl);
            default:
                await outputCache.EvictByTagAsync(CacheKeys.PublicEventsTag, cancellationToken);
                liveUpdates.NotifyAllWorkspacesChanged();
                TempData["SuccessMessage"] = "Registration confirmed.";
                return CreateRedirect(eventId, returnUrl);
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("registration-write")]
    public async Task<IActionResult> Cancel(int id, string? returnUrl, CancellationToken cancellationToken)
    {
        if (!int.TryParse(users.GetUserId(User), NumberStyles.Integer, CultureInfo.InvariantCulture, out var userId))
        {
            return Challenge();
        }

        var registration = await db
            .Registrations.AsNoTracking()
            .Where(r => r.RegistrationId == id && r.UserId == userId)
            .Select(r => new
            {
                r.Status,
                r.AttendanceStatus,
                r.Event.EndDateUtc,
            })
            .SingleOrDefaultAsync(cancellationToken);
        if (registration is null)
        {
            return NotFound();
        }

        if (registration.Status != RegistrationStatus.Confirmed)
        {
            TempData["ErrorMessage"] = "This registration is already cancelled.";
        }
        else if (registration.AttendanceStatus == AttendanceStatus.Present)
        {
            TempData["ErrorMessage"] = "Checked-in registrations cannot be cancelled.";
        }
        else if (registration.EndDateUtc <= clock.GetUtcNow().UtcDateTime)
        {
            TempData["ErrorMessage"] = "Registrations cannot be cancelled after the event has ended.";
        }
        else
        {
            var nowUtc = clock.GetUtcNow().UtcDateTime;
            var cancelled = await db
                .Registrations.Where(r =>
                    r.RegistrationId == id
                    && r.UserId == userId
                    && r.Status == RegistrationStatus.Confirmed
                    && r.AttendanceStatus != AttendanceStatus.Present
                    && r.Event.EndDateUtc > nowUtc
                )
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(r => r.Status, RegistrationStatus.Cancelled),
                    cancellationToken
                );

            if (cancelled > 0)
            {
                await outputCache.EvictByTagAsync(CacheKeys.PublicEventsTag, cancellationToken);
                liveUpdates.NotifyAllWorkspacesChanged();
                TempData["SuccessMessage"] = "Registration cancelled.";
            }
            else
            {
                TempData["ErrorMessage"] = "This registration can no longer be cancelled.";
            }
        }

        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction("Mine", "Registrations");
    }

    private async Task<string> GenerateUniqueCheckInTokenAsync(CancellationToken cancellationToken)
    {
        const int maxAttempts = 8;
        for (var attempt = 0; attempt < maxAttempts; attempt++)
        {
            var token = CheckInTokenGenerator.Generate();
            if (!await db.Registrations.AsNoTracking().AnyAsync(r => r.CheckInToken == token, cancellationToken))
            {
                return token;
            }
        }

        throw new InvalidOperationException("Unable to generate a unique check-in token.");
    }

    private IActionResult CreateRedirect(int eventId, string? returnUrl) =>
        Url.IsLocalUrl(returnUrl)
            ? LocalRedirect(returnUrl)
            : RedirectToAction("Details", "Events", new { id = eventId });

    private enum CreateOutcome
    {
        NotFound,
        AlreadyRegistered,
        ClosedOrFull,
        Confirmed,
    }
}
