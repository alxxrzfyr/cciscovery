using System.Globalization;
using System.Security.Claims;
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
using Microsoft.Extensions.Caching.Memory;

namespace CCIScovery.Web.Controllers;

[Authorize(Policy = AppPolicies.RequireOrganization)]
public sealed class OrganizationsController(
    AppDbContext db,
    UserManager<ApplicationUser> users,
    TimeProvider clock,
    LiveUpdateTracker liveUpdates,
    IMemoryCache cache,
    IOutputCacheStore outputCache,
    PosterStorage posters,
    ProfileImages images
) : Controller
{
    public const int PageSize = 25;
    private const int PublicFeedPageSize = 12;

    [AllowAnonymous]
    [HttpGet("/Organizations/{id:int}")]
    public async Task<IActionResult> Show(
        int id,
        string? scope = null,
        int page = 1,
        CancellationToken cancellationToken = default
    )
    {
        var org = await db
            .Organizations.AsNoTracking()
            .Where(o => o.OrganizationId == id && o.Status == OrganizationStatus.Verified)
            .Select(o => new
            {
                o.OrganizationId,
                o.Name,
                o.ShortCode,
                o.Description,
                o.ContactEmail,
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (org is null)
        {
            return NotFound();
        }

        var normalizedScope = ApprovedEventScopes.Normalize(scope);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var approved = db.Events.AsNoTracking().Where(e => e.OrganizationId == id && e.Status == EventStatus.Approved);

        var allCount = await approved.CountAsync(cancellationToken);
        var upcomingCount = await approved.CountAsync(e => e.EndDateUtc >= nowUtc, cancellationToken);
        var pastCount = allCount - upcomingCount;

        var scopedCount = normalizedScope switch
        {
            ApprovedEventScopes.Upcoming => upcomingCount,
            ApprovedEventScopes.Past => pastCount,
            _ => allCount,
        };

        var totalPages = Math.Max(1, (int)Math.Ceiling(scopedCount / (double)PublicFeedPageSize));
        page = Math.Clamp(page, 1, totalPages);

        List<EventCardViewModel> events;
        if (scopedCount == 0)
        {
            events = [];
        }
        else
        {
            var orderedQuery = normalizedScope switch
            {
                ApprovedEventScopes.Upcoming => approved
                    .Where(e => e.EndDateUtc >= nowUtc)
                    .OrderBy(e => e.StartDateUtc)
                    .ThenBy(e => e.EventId),
                ApprovedEventScopes.Past => approved
                    .Where(e => e.EndDateUtc < nowUtc)
                    .OrderByDescending(e => e.StartDateUtc)
                    .ThenByDescending(e => e.EventId),
                _ => approved
                    .OrderBy(e => e.EndDateUtc >= nowUtc ? 0 : 1)
                    .ThenByDescending(e => e.StartDateUtc)
                    .ThenByDescending(e => e.EventId),
            };

            var rawEvents = await orderedQuery
                .Skip((page - 1) * PublicFeedPageSize)
                .Take(PublicFeedPageSize)
                .Select(e => new
                {
                    e.EventId,
                    e.Title,
                    e.Category,
                    e.EventType,
                    e.StartDateUtc,
                    e.EndDateUtc,
                    e.RegistrationDeadlineUtc,
                    e.Venue,
                    e.Capacity,
                    e.PosterPath,
                    e.Description,
                    ConfirmedRegistrations = e.Registrations.Count(r => r.Status == RegistrationStatus.Confirmed),
                })
                .ToListAsync(cancellationToken);

            Dictionary<int, (int? RegistrationId, bool IsBookmarked)>? studentStates = null;
            if (
                rawEvents.Count > 0
                && User.IsInRole(AppRoles.Student)
                && int.TryParse(
                    User.FindFirstValue(ClaimTypes.NameIdentifier),
                    NumberStyles.Integer,
                    CultureInfo.InvariantCulture,
                    out var studentUserId
                )
            )
            {
                var eventIds = rawEvents.Select(e => e.EventId).ToArray();
                var states = await db
                    .Events.AsNoTracking()
                    .Where(e => eventIds.Contains(e.EventId))
                    .Select(e => new
                    {
                        e.EventId,
                        RegistrationId = e
                            .Registrations.Where(r =>
                                r.UserId == studentUserId && r.Status == RegistrationStatus.Confirmed
                            )
                            .Select(r => (int?)r.RegistrationId)
                            .FirstOrDefault(),
                        IsBookmarked = e.Bookmarks.Any(b => b.UserId == studentUserId),
                    })
                    .ToListAsync(cancellationToken);
                studentStates = states.ToDictionary(s => s.EventId, s => (s.RegistrationId, s.IsBookmarked));
            }

            events = rawEvents
                .Select(e =>
                {
                    int? regId = null;
                    var isBookmarked = false;
                    if (studentStates is not null && studentStates.TryGetValue(e.EventId, out var state))
                    {
                        regId = state.RegistrationId;
                        isBookmarked = state.IsBookmarked;
                    }

                    return new EventCardViewModel(
                        e.EventId,
                        e.Title,
                        org.Name,
                        org.ShortCode,
                        e.Category,
                        e.EventType,
                        e.StartDateUtc,
                        e.EndDateUtc,
                        e.Venue,
                        e.Capacity,
                        e.ConfirmedRegistrations,
                        e.RegistrationDeadlineUtc,
                        regId.HasValue,
                        regId,
                        isBookmarked,
                        e.EndDateUtc >= nowUtc
                            && EventCapacityCalculator.IsRegistrationOpen(
                                EventStatus.Approved,
                                e.RegistrationDeadlineUtc,
                                e.Capacity,
                                e.ConfirmedRegistrations,
                                nowUtc
                            ),
                        e.PosterPath,
                        e.Description
                    )
                    {
                        OrganizationId = org.OrganizationId,
                    };
                })
                .ToList();
        }

        ViewData["NeedsEventsCss"] = true;
        return View(
            new OrganizationPublicProfileViewModel
            {
                OrganizationId = org.OrganizationId,
                Name = org.Name,
                ShortCode = org.ShortCode,
                Description = org.Description,
                ContactEmail = org.ContactEmail,
                HasLogo = images.Organization(org.OrganizationId).Exists,
                Events = events,
                Scope = normalizedScope,
                AllCount = allCount,
                UpcomingCount = upcomingCount,
                PastCount = pastCount,
                Page = page,
                TotalPages = totalPages,
            }
        );
    }

    [AllowAnonymous]
    [HttpGet("/Organizations/{id:int}/Logo")]
    [AllowPrivateRevalidation]
    public async Task<IActionResult> PublicLogo(int id, CancellationToken cancellationToken)
    {
        if (
            !await db
                .Organizations.AsNoTracking()
                .AnyAsync(o => o.OrganizationId == id && o.Status == OrganizationStatus.Verified, cancellationToken)
        )
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "public, no-cache, must-revalidate";
        return await images.Organization(id).ReadAsync(Request, cancellationToken);
    }

    [HttpGet]
    public async Task<IActionResult> Manage(int page = 1, CancellationToken cancellationToken = default)
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null)
        {
            return Challenge();
        }

        if (user.OrganizationId is null || user.Organization is null)
        {
            ViewData["OrganizationStatus"] = null;
            return View(
                new OrganizerWorkspaceViewModel(
                    user.FullName,
                    OrganizationName: null,
                    OrganizationStatus: null,
                    Events: [],
                    Page: 1,
                    TotalPages: 1
                )
            );
        }

        var query = db.Events.AsNoTracking().Where(e => e.OrganizationId == user.OrganizationId.Value);

        var count = await query.CountAsync(cancellationToken);
        var totalPages = Math.Max(1, (int)Math.Ceiling(count / (double)PageSize));
        page = Math.Clamp(page, 1, totalPages);

        var events =
            count == 0
                ? []
                : await query
                    .OrderByDescending(e => e.CreatedAtUtc)
                    .ThenBy(e => e.EventId)
                    .Skip((page - 1) * PageSize)
                    .Take(PageSize)
                    .Select(e => new OrganizerEventRowViewModel(
                        e.EventId,
                        e.Title,
                        e.Status,
                        e.StartDateUtc,
                        e.Capacity,
                        e.Registrations.Count(r => r.Status == RegistrationStatus.Confirmed),
                        e.ReturnReason,
                        e.EventType
                    ))
                    .ToListAsync(cancellationToken);

        var org = user.Organization;
        var orgName = org.Name;
        var orgStatus = org.Status;
        var orgId = user.OrganizationId.Value;
        var hasLogo = images.Organization(orgId).Exists;
        ViewData["OrganizationStatus"] = orgStatus;

        return View(
            new OrganizerWorkspaceViewModel(
                user.FullName,
                orgName,
                orgStatus,
                events,
                page,
                totalPages,
                OrganizationId: org?.OrganizationId ?? orgId,
                OrganizationShortCode: org?.ShortCode,
                OrganizationDescription: org?.Description,
                ContactEmail: org?.ContactEmail,
                HasLogo: hasLogo,
                OrganizationCreatedAtUtc: org?.CreatedAtUtc
            )
        );
    }

    [HttpGet("/Organizations/Events/Create")]
    public async Task<IActionResult> CreateEvent(CancellationToken cancellationToken)
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null)
        {
            return Challenge();
        }

        if (EnsureManageableOrganization(user, out _) is { } blocked)
        {
            return blocked;
        }

        ViewData["OrganizationStatus"] = user.Organization!.Status;
        return View(new OrganizationEventInputModel());
    }

    [HttpPost("/Organizations/Events/Create")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(PosterStorage.MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = PosterStorage.MaxRequestBytes)]
    public async Task<IActionResult> CreateEvent(OrganizationEventInputModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null)
        {
            return Challenge();
        }

        if (EnsureManageableOrganization(user, out var organizationId, isProfileAction: true) is { } blocked)
        {
            return blocked;
        }

        ValidateEventInput(input, out var startDateUtc, out var endDateUtc, out var registrationDeadlineUtc);
        var posterExtension = await ValidatePosterAsync(input, cancellationToken);
        if (!ModelState.IsValid)
        {
            ViewData["OrganizationStatus"] = user.Organization!.Status;
            return View(input);
        }

        var posterPath = posterExtension is null
            ? null
            : await posters.SaveAsync(input.PosterFile!, posterExtension, cancellationToken);

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var evt = new Event
        {
            OrganizationId = organizationId,
            CreatedByUserId = user.Id,
            Title = input.Title.Trim(),
            Description = input.Description.Trim(),
            Category = input.Category!.Value,
            EventType = input.EventType!.Value,
            StartDateUtc = startDateUtc,
            EndDateUtc = endDateUtc,
            RegistrationDeadlineUtc = registrationDeadlineUtc,
            Venue = input.Venue.Trim(),
            VenueMapUrl = string.IsNullOrWhiteSpace(input.VenueMapUrl) ? null : input.VenueMapUrl.Trim(),
            Capacity = input.Capacity,
            PosterPath = posterPath,
            Status = EventStatus.Draft,
            CreatedAtUtc = nowUtc,
        };

        db.Events.Add(evt);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            await posters.TryDeleteAsync(posterPath, CancellationToken.None);
            throw;
        }

        liveUpdates.NotifyOrganizationsChanged();
        liveUpdates.NotifyAdminChanged();
        TempData["SuccessMessage"] = "Draft event created.";
        return RedirectToAction(nameof(Manage));
    }

    [HttpGet("/Organizations/Events/Edit/{id:int}")]
    public async Task<IActionResult> EditEvent(int id, CancellationToken cancellationToken)
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null)
        {
            return Challenge();
        }

        if (EnsureManageableOrganization(user, out var organizationId, isProfileAction: true) is { } blocked)
        {
            return blocked;
        }

        var evt = await FindEditableEventAsync(id, organizationId, cancellationToken);
        if (evt is null)
        {
            return NotFound();
        }

        ViewData["OrganizationStatus"] = user.Organization!.Status;
        return View(ToInputModel(evt));
    }

    [HttpPost("/Organizations/Events/Edit/{id:int}")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(PosterStorage.MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = PosterStorage.MaxRequestBytes)]
    public async Task<IActionResult> EditEvent(
        int id,
        OrganizationEventInputModel input,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(input);

        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null)
        {
            return Challenge();
        }

        if (EnsureManageableOrganization(user, out var organizationId, isProfileAction: true) is { } blocked)
        {
            return blocked;
        }

        var evt = await FindEditableEventAsync(id, organizationId, cancellationToken);
        if (evt is null)
        {
            return NotFound();
        }

        ValidateEventInput(input, out var startDateUtc, out var endDateUtc, out var registrationDeadlineUtc);
        var posterExtension = await ValidatePosterAsync(input, cancellationToken);
        if (!ModelState.IsValid)
        {
            input.EventId = id;
            input.ExistingPosterPath = evt.PosterPath;
            input.EventStatus = evt.Status;
            input.ReturnReason = evt.ReturnReason;
            ViewData["OrganizationStatus"] = user.Organization!.Status;
            return View(input);
        }

        // A new upload replaces the saved poster; otherwise RemovePoster returns the event to its generated artwork.
        var previousPosterPath = evt.PosterPath;
        var expectedUpdatedAtUtc = evt.UpdatedAtUtc;
        string? savedPosterPath = null;
        var posterPath = previousPosterPath;
        if (posterExtension is not null)
        {
            savedPosterPath = await posters.SaveAsync(input.PosterFile!, posterExtension, cancellationToken);
            posterPath = savedPosterPath;
        }
        else if (input.RemovePoster)
        {
            posterPath = null;
        }

        var title = input.Title.Trim();
        var description = input.Description.Trim();
        var category = input.Category!.Value;
        var eventType = input.EventType!.Value;
        var venue = input.Venue.Trim();
        var venueMapUrl = string.IsNullOrWhiteSpace(input.VenueMapUrl) ? null : input.VenueMapUrl.Trim();
        var capacity = input.Capacity;
        var updatedAtUtc = clock.GetUtcNow().UtcDateTime;

        int updated;
        try
        {
            updated = await db
                .Events.Where(e =>
                    e.EventId == id
                    && e.OrganizationId == organizationId
                    && (e.Status == EventStatus.Draft || e.Status == EventStatus.Rejected)
                    && e.UpdatedAtUtc == expectedUpdatedAtUtc
                    && e.PosterPath == previousPosterPath
                )
                .ExecuteUpdateAsync(
                    setters =>
                        setters
                            .SetProperty(e => e.Title, title)
                            .SetProperty(e => e.Description, description)
                            .SetProperty(e => e.Category, category)
                            .SetProperty(e => e.EventType, eventType)
                            .SetProperty(e => e.StartDateUtc, startDateUtc)
                            .SetProperty(e => e.EndDateUtc, endDateUtc)
                            .SetProperty(e => e.RegistrationDeadlineUtc, registrationDeadlineUtc)
                            .SetProperty(e => e.Venue, venue)
                            .SetProperty(e => e.VenueMapUrl, venueMapUrl)
                            .SetProperty(e => e.Capacity, capacity)
                            .SetProperty(e => e.PosterPath, posterPath)
                            .SetProperty(e => e.UpdatedAtUtc, updatedAtUtc),
                    cancellationToken
                );
        }
        catch
        {
            await posters.TryDeleteAsync(savedPosterPath, CancellationToken.None);
            throw;
        }

        if (updated == 0)
        {
            await posters.TryDeleteAsync(savedPosterPath, CancellationToken.None);
            TempData["ErrorMessage"] =
                "This event was updated or its status changed while you were editing. Reload the event and try again.";
            return RedirectToAction(nameof(Manage));
        }

        if (!string.Equals(previousPosterPath, posterPath, StringComparison.Ordinal))
        {
            await posters.TryDeleteAsync(previousPosterPath, CancellationToken.None);
        }

        liveUpdates.NotifyOrganizationsChanged();
        liveUpdates.NotifyAdminChanged();
        TempData["SuccessMessage"] =
            evt.Status == EventStatus.Rejected ? "Returned event updated." : "Draft event updated.";
        return RedirectToAction(nameof(Manage));
    }

    [HttpPost("/Organizations/Events/Submit/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SubmitEvent(
        int id,
        int? page = null,
        CancellationToken cancellationToken = default
    )
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null)
        {
            return Challenge();
        }

        if (EnsureManageableOrganization(user, out var organizationId, page) is { } blocked)
        {
            return blocked;
        }

        var evt = await db.Events.AsNoTracking().SingleOrDefaultAsync(e => e.EventId == id, cancellationToken);
        if (evt is null || evt.OrganizationId != organizationId)
        {
            return NotFound();
        }

        if (evt.Status is not EventStatus.Draft and not EventStatus.Rejected)
        {
            TempData["ErrorMessage"] = "Only draft or returned events can be submitted.";
            return RedirectToManage(page);
        }

        var organizationStatus = await db
            .Organizations.AsNoTracking()
            .Where(o => o.OrganizationId == organizationId)
            .Select(o => (OrganizationStatus?)o.Status)
            .SingleOrDefaultAsync(cancellationToken);

        if (organizationStatus is not OrganizationStatus.Verified)
        {
            TempData["ErrorMessage"] = "Only events from verified organizations can be submitted.";
            return RedirectToManage(page);
        }

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        if (evt.EndDateUtc <= nowUtc)
        {
            TempData["ErrorMessage"] = "This event has already ended. Update the schedule before submitting.";
            return RedirectToManage(page);
        }

        var updated = await db
            .Events.Where(e =>
                e.EventId == id
                && e.OrganizationId == organizationId
                && (e.Status == EventStatus.Draft || e.Status == EventStatus.Rejected)
                && e.Organization.Status == OrganizationStatus.Verified
                && e.EndDateUtc > nowUtc
            )
            .ExecuteUpdateAsync(
                setters =>
                    setters
                        .SetProperty(e => e.Status, EventStatus.PendingApproval)
                        .SetProperty(e => e.ReturnReason, (string?)null)
                        .SetProperty(e => e.UpdatedAtUtc, nowUtc),
                cancellationToken
            );

        if (updated == 0)
        {
            TempData["ErrorMessage"] =
                "This event could not be submitted because its status, schedule, or organization verification changed.";
            return RedirectToManage(page);
        }

        liveUpdates.NotifyOrganizationsChanged();
        liveUpdates.NotifyAdminChanged();
        TempData["SuccessMessage"] = "Event submitted for approval.";
        return RedirectToManage(page);
    }

    [HttpPost("/Organizations/Events/Delete/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteEvent(
        int id,
        int? page = null,
        CancellationToken cancellationToken = default
    )
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null)
        {
            return Challenge();
        }

        if (EnsureManageableOrganization(user, out var organizationId, page) is { } blocked)
        {
            return blocked;
        }

        var evt = await db
            .Events.AsNoTracking()
            .Where(e => e.EventId == id)
            .Select(e => new
            {
                e.EventId,
                e.OrganizationId,
                e.Status,
                e.PosterPath,
                HasRegistrations = e.Registrations.Any(),
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (evt is null || evt.OrganizationId != organizationId)
        {
            return NotFound();
        }

        if (evt.Status is not EventStatus.Draft and not EventStatus.Rejected)
        {
            TempData["ErrorMessage"] = "Only draft or returned events can be deleted.";
            return RedirectToManage(page);
        }

        if (evt.HasRegistrations)
        {
            TempData["ErrorMessage"] = "Events with existing registrations cannot be deleted.";
            return RedirectToManage(page);
        }

        var deleted = await db
            .Events.Where(e =>
                e.EventId == id
                && e.OrganizationId == organizationId
                && (e.Status == EventStatus.Draft || e.Status == EventStatus.Rejected)
                && !e.Registrations.Any()
            )
            .ExecuteDeleteAsync(cancellationToken);

        if (deleted == 0)
        {
            TempData["ErrorMessage"] = "This event could not be deleted because its status changed.";
            return RedirectToManage(page);
        }

        await posters.TryDeleteAsync(evt.PosterPath, CancellationToken.None);
        liveUpdates.NotifyOrganizationsChanged();
        liveUpdates.NotifyAdminChanged();
        TempData["SuccessMessage"] = "Event deleted.";
        return RedirectToManage(page);
    }

    [HttpGet("/Organizations/Events/Participants/{id:int}")]
    public async Task<IActionResult> Participants(int id, int page = 1, CancellationToken cancellationToken = default)
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null)
        {
            return Challenge();
        }

        if (EnsureManageableOrganization(user, out var organizationId, isProfileAction: true) is { } blocked)
        {
            return blocked;
        }

        var query = db.Events.AsNoTracking().Where(e => e.OrganizationId == organizationId);

        var row = await query
            .Where(e => e.EventId == id)
            .Select(e => new
            {
                e.EventId,
                e.Title,
                e.Status,
                OrganizationStatus = e.Organization.Status,
                e.Capacity,
                e.EventType,
                ConfirmedCount = e.Registrations.Count(r => r.Status == RegistrationStatus.Confirmed),
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return NotFound();
        }

        var totalPages = Math.Max(1, (int)Math.Ceiling(row.ConfirmedCount / (double)PageSize));
        page = Math.Clamp(page, 1, totalPages);

        var participants =
            row.ConfirmedCount == 0
                ? []
                : await db
                    .Registrations.AsNoTracking()
                    .Where(r => r.EventId == id && r.Status == RegistrationStatus.Confirmed)
                    .OrderBy(r => r.RegisteredAtUtc)
                    .ThenBy(r => r.RegistrationId)
                    .Skip((page - 1) * PageSize)
                    .Take(PageSize)
                    .Select(r => new EventParticipantRowViewModel(
                        r.RegistrationId,
                        r.User.FullName,
                        r.User.StudentNumber,
                        r.User.ProgramCode,
                        r.AttendanceStatus,
                        r.RegisteredAtUtc
                    ))
                    .ToListAsync(cancellationToken);

        ViewData["OrganizationStatus"] = row.OrganizationStatus;
        return View(
            new EventParticipantsViewModel(
                row.EventId,
                row.Title,
                row.Capacity,
                row.ConfirmedCount,
                EventCapacityCalculator.RemainingSeats(row.Capacity, row.ConfirmedCount),
                participants,
                page,
                totalPages,
                row.Status,
                row.OrganizationStatus,
                row.EventType
            )
        );
    }

    [HttpGet("/Organizations/Logo")]
    [AllowPrivateRevalidation]
    public async Task<IActionResult> Logo(CancellationToken cancellationToken)
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null || !TryGetManageableOrganizationId(user, out var id))
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "private, no-cache, must-revalidate";
        Response.Headers.Vary = "Cookie";
        return await images.Organization(id).ReadAsync(Request, cancellationToken);
    }

    [HttpPost("/Organizations/Logo")]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("profile-image")]
    [RequestSizeLimit(PosterStorage.MaxRequestBytes)]
    public async Task<IActionResult> Logo(IFormFile? image, bool remove, CancellationToken cancellationToken)
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null)
        {
            return Challenge();
        }
        if (!TryGetManageableOrganizationId(user, out var id))
        {
            return Forbid();
        }
        var error = await images.Organization(id).UpdateAsync(image, remove, cancellationToken);
        if (error is null)
        {
            liveUpdates.NotifyOrganizationsChanged();
            liveUpdates.NotifyEventsChanged();
        }
        TempData[error is null ? "SuccessMessage" : "ErrorMessage"] = error
            ?? (remove ? "Logo removed." : "Logo updated.");
        return RedirectToAction(nameof(Profile));
    }

    [HttpGet("/Organizations/Profile")]
    public async Task<IActionResult> Profile(CancellationToken cancellationToken)
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null)
        {
            return Challenge();
        }

        if (EnsureManageableOrganization(user, out _, isProfileAction: true) is { } blocked)
        {
            return blocked;
        }

        ViewData["OrganizationStatus"] = user.Organization!.Status;
        return View(ToProfileInputModel(user.Organization!));
    }

    [HttpPost("/Organizations/Profile")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Profile(OrganizationProfileInputModel input, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(input);

        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null)
        {
            return Challenge();
        }

        if (EnsureManageableOrganization(user, out var organizationId, isProfileAction: true) is { } blocked)
        {
            return blocked;
        }

        input.OrganizationId = organizationId;

        var organization = await db.Organizations.SingleOrDefaultAsync(
            o => o.OrganizationId == input.OrganizationId,
            cancellationToken
        );
        if (organization is null)
        {
            TempData["ErrorMessage"] = "Organization not found.";
            return RedirectToAction(nameof(Manage));
        }

        if (organization.Status == OrganizationStatus.Suspended)
        {
            TempData["ErrorMessage"] = "Your organization is suspended and cannot update its profile.";
            return RedirectToAction(nameof(Manage));
        }

        input.Status = organization.Status;
        await ValidateProfileInputAsync(input, cancellationToken);
        if (!ModelState.IsValid)
        {
            ViewData["OrganizationStatus"] = organization.Status;
            return View(input);
        }

        organization.Name = input.Name.Trim();
        organization.ShortCode = input.ShortCode.Trim().ToUpperInvariant();
        organization.Description = input.Description.Trim();
        organization.ContactEmail = string.IsNullOrWhiteSpace(input.ContactEmail) ? null : input.ContactEmail.Trim();

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            var shortCode = input.ShortCode.Trim().ToUpperInvariant();
            var duplicate = await db
                .Organizations.AsNoTracking()
                .AnyAsync(o => o.ShortCode == shortCode && o.OrganizationId != input.OrganizationId, cancellationToken);
            if (duplicate)
            {
                ModelState.AddModelError(nameof(input.ShortCode), "Short code is already in use.");
            }
            else
            {
                ModelState.AddModelError(
                    string.Empty,
                    "Unable to save your organization profile right now. Please try again."
                );
            }

            return View(input);
        }

        cache.Remove(CacheKeys.VerifiedOrganizations);
        await outputCache.EvictByTagAsync(CacheKeys.PublicEventsTag, cancellationToken);
        liveUpdates.NotifyAllWorkspacesChanged();
        TempData["SuccessMessage"] = "Organization profile updated.";
        return RedirectToAction(nameof(Profile));
    }

    private async Task<ApplicationUser?> GetCurrentUserAsync(CancellationToken cancellationToken)
    {
        var rawUserId = users.GetUserId(User);
        if (!int.TryParse(rawUserId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var userId))
        {
            return null;
        }

        return await db
            .Users.AsNoTracking()
            .Include(u => u.Organization)
            .SingleOrDefaultAsync(u => u.Id == userId, cancellationToken);
    }

    private RedirectToActionResult? EnsureManageableOrganization(
        ApplicationUser user,
        out int organizationId,
        int? page = null,
        bool isProfileAction = false
    )
    {
        if (user.OrganizationId is not { } orgId)
        {
            organizationId = 0;
            TempData["ErrorMessage"] = "Your account is not linked to an organization.";
            return RedirectToManage(page);
        }

        if (user.Organization is null)
        {
            organizationId = 0;
            TempData["ErrorMessage"] = "Organization not found.";
            return RedirectToManage(page);
        }

        if (user.Organization.Status == OrganizationStatus.Suspended)
        {
            organizationId = 0;
            TempData["ErrorMessage"] = isProfileAction
                ? "Your organization is suspended and cannot update its profile."
                : "Your organization is suspended and cannot manage events.";
            return RedirectToManage(page);
        }

        organizationId = orgId;
        return null;
    }

    private static bool TryGetManageableOrganizationId(ApplicationUser user, out int organizationId)
    {
        if (user.OrganizationId is { } orgId && user.Organization is { Status: not OrganizationStatus.Suspended })
        {
            organizationId = orgId;
            return true;
        }

        organizationId = 0;
        return false;
    }

    private RedirectToActionResult RedirectToManage(int? page = null) =>
        page is > 1 ? RedirectToAction(nameof(Manage), new { page }) : RedirectToAction(nameof(Manage));

    private async Task<Event?> FindEditableEventAsync(int id, int organizationId, CancellationToken cancellationToken)
    {
        var evt = await db.Events.AsNoTracking().SingleOrDefaultAsync(e => e.EventId == id, cancellationToken);
        if (evt is null || evt.OrganizationId != organizationId)
        {
            return null;
        }

        if (evt.Status is not EventStatus.Draft and not EventStatus.Rejected)
        {
            return null;
        }

        return evt;
    }

    private bool HasModelError(string key) => ModelState.TryGetValue(key, out var entry) && entry.Errors.Count > 0;

    private async Task ValidateProfileInputAsync(
        OrganizationProfileInputModel input,
        CancellationToken cancellationToken
    )
    {
        if (!HasModelError(nameof(input.Name)) && input.Name?.Trim().Length is not >= 3)
        {
            ModelState.AddModelError(nameof(input.Name), "Name must be at least 3 characters.");
        }

        if (!HasModelError(nameof(input.ShortCode)) && input.ShortCode?.Trim().Length is not >= 2)
        {
            ModelState.AddModelError(nameof(input.ShortCode), "Short code must be at least 2 characters.");
        }

        if (!HasModelError(nameof(input.Description)) && input.Description?.Trim().Length is not >= 10)
        {
            ModelState.AddModelError(nameof(input.Description), "Description must be at least 10 characters.");
        }

        if (string.IsNullOrWhiteSpace(input.ShortCode) || HasModelError(nameof(input.ShortCode)))
        {
            return;
        }

        var shortCode = input.ShortCode.Trim().ToUpperInvariant();
        var duplicate = await db
            .Organizations.AsNoTracking()
            .AnyAsync(o => o.ShortCode == shortCode && o.OrganizationId != input.OrganizationId, cancellationToken);
        if (duplicate)
        {
            ModelState.AddModelError(nameof(input.ShortCode), "Short code is already in use.");
        }
    }

    private static OrganizationProfileInputModel ToProfileInputModel(Organization organization) =>
        new()
        {
            OrganizationId = organization.OrganizationId,
            Name = organization.Name,
            ShortCode = organization.ShortCode,
            Description = organization.Description,
            ContactEmail = organization.ContactEmail,
            Status = organization.Status,
        };

    private void ValidateEventInput(
        OrganizationEventInputModel input,
        out DateTime startUtc,
        out DateTime endUtc,
        out DateTime deadlineUtc
    )
    {
        startUtc = default;
        endUtc = default;
        deadlineUtc = default;

        if (!HasModelError(nameof(input.Category)) && (input.Category is not { } cat || !Enum.IsDefined(cat)))
        {
            ModelState.AddModelError(nameof(input.Category), "Select a valid category.");
        }

        if (!HasModelError(nameof(input.EventType)) && (input.EventType is not { } et || !Enum.IsDefined(et)))
        {
            ModelState.AddModelError(nameof(input.EventType), "Select a valid event type.");
        }

        if (!HasModelError(nameof(input.Title)) && input.Title?.Trim().Length is not >= 3)
        {
            ModelState.AddModelError(nameof(input.Title), "Title must be at least 3 characters.");
        }

        if (!HasModelError(nameof(input.Description)) && input.Description?.Trim().Length is not >= 10)
        {
            ModelState.AddModelError(nameof(input.Description), "Description must be at least 10 characters.");
        }

        if (!HasModelError(nameof(input.Venue)) && input.Venue?.Trim().Length is not >= 2)
        {
            ModelState.AddModelError(nameof(input.Venue), "Venue must be at least 2 characters.");
        }

        DateTime? parsedStartUtc = null;
        if (input.StartDateLocal is { } startLocal)
        {
            if (PhilippineTime.TryToUtc(startLocal, out var converted))
            {
                parsedStartUtc = converted;
                startUtc = converted;
            }
            else if (!HasModelError(nameof(input.StartDateLocal)))
            {
                ModelState.AddModelError(nameof(input.StartDateLocal), "Enter a valid start date and time.");
            }
        }

        DateTime? parsedEndUtc = null;
        if (input.EndDateLocal is { } endLocal)
        {
            if (PhilippineTime.TryToUtc(endLocal, out var converted))
            {
                parsedEndUtc = converted;
                endUtc = converted;
            }
            else if (!HasModelError(nameof(input.EndDateLocal)))
            {
                ModelState.AddModelError(nameof(input.EndDateLocal), "Enter a valid end date and time.");
            }
        }

        DateTime? parsedDeadlineUtc = null;
        if (input.RegistrationDeadlineLocal is { } deadlineLocal)
        {
            if (PhilippineTime.TryToUtc(deadlineLocal, out var converted))
            {
                parsedDeadlineUtc = converted;
                deadlineUtc = converted;
            }
            else if (!HasModelError(nameof(input.RegistrationDeadlineLocal)))
            {
                ModelState.AddModelError(
                    nameof(input.RegistrationDeadlineLocal),
                    "Enter a valid registration deadline."
                );
            }
        }

        var nowUtc = clock.GetUtcNow().UtcDateTime;

        if (parsedStartUtc is { } validStart && parsedEndUtc is { } validEnd && validEnd <= validStart)
        {
            ModelState.AddModelError(nameof(input.EndDateLocal), "End date must be after start date.");
        }

        if (parsedEndUtc is { } checkedEnd && checkedEnd <= nowUtc && !HasModelError(nameof(input.EndDateLocal)))
        {
            ModelState.AddModelError(nameof(input.EndDateLocal), "Event end date must be in the future.");
        }

        if (
            parsedStartUtc is { } deadlineStart
            && parsedDeadlineUtc is { } validDeadline
            && validDeadline > deadlineStart
        )
        {
            ModelState.AddModelError(
                nameof(input.RegistrationDeadlineLocal),
                "Registration deadline must be on or before the start date."
            );
        }

        if (!HasModelError(nameof(input.Capacity)) && input.Capacity < 1)
        {
            ModelState.AddModelError(nameof(input.Capacity), "Capacity must be at least 1.");
        }

        if (!HasModelError(nameof(input.VenueMapUrl)) && !string.IsNullOrWhiteSpace(input.VenueMapUrl))
        {
            var trimmed = input.VenueMapUrl.Trim();
            if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            {
                ModelState.AddModelError(nameof(input.VenueMapUrl), "Venue map URL must be a valid https:// URL.");
            }
        }
    }

    private async Task<string?> ValidatePosterAsync(
        OrganizationEventInputModel input,
        CancellationToken cancellationToken
    )
    {
        if (input.PosterFile is not { } file)
        {
            return null;
        }

        var result = await PosterStorage.ValidateAsync(file, cancellationToken);
        if (!result.IsValid)
        {
            ModelState.AddModelError(nameof(input.PosterFile), result.Error!);
            return null;
        }

        return result.Extension;
    }

    private static DateTime ToPhilippineLocalMinute(DateTime utc)
    {
        var local = PhilippineTime.ToLocal(DateTime.SpecifyKind(utc, DateTimeKind.Utc));
        return new DateTime(local.Year, local.Month, local.Day, local.Hour, local.Minute, 0, DateTimeKind.Unspecified);
    }

    private static OrganizationEventInputModel ToInputModel(Event evt) =>
        new()
        {
            EventId = evt.EventId,
            Title = evt.Title,
            Description = evt.Description,
            Category = evt.Category,
            EventType = evt.EventType,
            StartDateLocal = ToPhilippineLocalMinute(evt.StartDateUtc),
            EndDateLocal = ToPhilippineLocalMinute(evt.EndDateUtc),
            RegistrationDeadlineLocal = ToPhilippineLocalMinute(evt.RegistrationDeadlineUtc),
            Venue = evt.Venue,
            VenueMapUrl = evt.VenueMapUrl,
            Capacity = evt.Capacity,
            ExistingPosterPath = evt.PosterPath,
            EventStatus = evt.Status,
            ReturnReason = evt.ReturnReason,
        };
}
