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
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace CCIScovery.Web.Controllers;

[Authorize(Policy = AppPolicies.RequireOrganization)]
public sealed class OrganizationsController(
    AppDbContext db,
    UserManager<ApplicationUser> users,
    TimeProvider clock,
    IMemoryCache cache,
    IOutputCacheStore outputCache,
    PosterStorage posters,
    ProfileImages images
) : Controller
{
    public const int PageSize = 25;

    public async Task<IActionResult> Manage(int page = 1, CancellationToken cancellationToken = default)
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null)
        {
            return Challenge();
        }

        if (user.OrganizationId is null)
        {
            return Forbid();
        }

        var query = db.Events.AsNoTracking().Where(e => e.OrganizationId == user.OrganizationId.Value);

        var count = await query.CountAsync(cancellationToken);
        var totalPages = Math.Max(1, (int)Math.Ceiling(count / (double)PageSize));
        page = Math.Clamp(page, 1, totalPages);

        var events = await query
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
                e.Registrations.Count(r => r.Status == RegistrationStatus.Confirmed)
            ))
            .ToListAsync(cancellationToken);

        var orgName = user.Organization?.Name;
        var orgStatus = user.Organization?.Status;

        return View(new OrganizerWorkspaceViewModel(user.FullName, orgName, orgStatus, events, page, totalPages));
    }

    [HttpGet("/Organizations/Events/Create")]
    public async Task<IActionResult> CreateEvent(CancellationToken cancellationToken)
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null)
        {
            return Challenge();
        }

        if (!TryGetManageableOrganizationId(user, out _))
        {
            TempData["ErrorMessage"] = "Your account is not linked to an organization.";
            return RedirectToAction(nameof(Manage));
        }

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

        if (!TryGetManageableOrganizationId(user, out var organizationId))
        {
            TempData["ErrorMessage"] = "Your account is not linked to an organization.";
            return RedirectToAction(nameof(Manage));
        }

        await ValidateEventInputAsync(input);
        var posterExtension = await ValidatePosterAsync(input, cancellationToken);
        if (!ModelState.IsValid)
        {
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
            StartDateUtc = ToUtc(input.StartDateLocal!.Value),
            EndDateUtc = ToUtc(input.EndDateLocal!.Value),
            RegistrationDeadlineUtc = ToUtc(input.RegistrationDeadlineLocal!.Value),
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
            posters.TryDelete(posterPath);
            throw;
        }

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

        var evt = await FindEditableEventAsync(id, user, cancellationToken);
        if (evt is null)
        {
            return NotFound();
        }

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

        var evt = await FindEditableEventAsync(id, user, cancellationToken);
        if (evt is null)
        {
            return NotFound();
        }

        await ValidateEventInputAsync(input);
        var posterExtension = await ValidatePosterAsync(input, cancellationToken);
        if (!ModelState.IsValid)
        {
            input.EventId = id;
            input.ExistingPosterPath = evt.PosterPath;
            return View(input);
        }

        // A new upload replaces the saved poster; otherwise RemovePoster returns the event to its generated artwork.
        var previousPosterPath = evt.PosterPath;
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
        var startDateUtc = ToUtc(input.StartDateLocal!.Value);
        var endDateUtc = ToUtc(input.EndDateLocal!.Value);
        var registrationDeadlineUtc = ToUtc(input.RegistrationDeadlineLocal!.Value);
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
                    && e.OrganizationId == user.OrganizationId!.Value
                    && (e.Status == EventStatus.Draft || e.Status == EventStatus.Rejected)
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
            posters.TryDelete(savedPosterPath);
            throw;
        }

        if (updated == 0)
        {
            posters.TryDelete(savedPosterPath);
            TempData["ErrorMessage"] = "This event can no longer be edited because its status changed.";
            return RedirectToAction(nameof(Manage));
        }

        if (!string.Equals(previousPosterPath, posterPath, StringComparison.Ordinal))
        {
            posters.TryDelete(previousPosterPath);
        }

        TempData["SuccessMessage"] = "Draft event updated.";
        return RedirectToAction(nameof(Manage));
    }

    [HttpPost("/Organizations/Events/Submit/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SubmitEvent(int id, CancellationToken cancellationToken)
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null)
        {
            return Challenge();
        }

        var evt = await db.Events.SingleOrDefaultAsync(e => e.EventId == id, cancellationToken);
        if (evt is null || !CanAccessOrganization(user, evt.OrganizationId))
        {
            return NotFound();
        }

        if (evt.Status is not EventStatus.Draft and not EventStatus.Rejected)
        {
            TempData["ErrorMessage"] = "Only draft or returned events can be submitted.";
            return RedirectToAction(nameof(Manage));
        }

        var organizationStatus = await db
            .Organizations.AsNoTracking()
            .Where(o => o.OrganizationId == evt.OrganizationId)
            .Select(o => (OrganizationStatus?)o.Status)
            .SingleOrDefaultAsync(cancellationToken);

        if (organizationStatus is not OrganizationStatus.Verified)
        {
            TempData["ErrorMessage"] = "Only events from verified organizations can be submitted.";
            return RedirectToAction(nameof(Manage));
        }

        var updatedAtUtc = clock.GetUtcNow().UtcDateTime;
        var updated = await db
            .Events.Where(e =>
                e.EventId == id
                && e.OrganizationId == evt.OrganizationId
                && (e.Status == EventStatus.Draft || e.Status == EventStatus.Rejected)
            )
            .ExecuteUpdateAsync(
                setters =>
                    setters
                        .SetProperty(e => e.Status, EventStatus.PendingApproval)
                        .SetProperty(e => e.UpdatedAtUtc, updatedAtUtc),
                cancellationToken
            );

        if (updated == 0)
        {
            TempData["ErrorMessage"] = "Only draft or returned events can be submitted.";
            return RedirectToAction(nameof(Manage));
        }

        TempData["SuccessMessage"] = "Event submitted for approval.";
        return RedirectToAction(nameof(Manage));
    }

    [HttpGet("/Organizations/Events/Participants/{id:int}")]
    public async Task<IActionResult> Participants(int id, int page = 1, CancellationToken cancellationToken = default)
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null)
        {
            return Challenge();
        }

        if (!TryGetManageableOrganizationId(user, out var organizationId))
        {
            return NotFound();
        }

        var query = db.Events.AsNoTracking().Where(e => e.OrganizationId == organizationId);

        var row = await query
            .Where(e => e.EventId == id)
            .Select(e => new
            {
                e.EventId,
                e.Title,
                e.Capacity,
                ConfirmedCount = e.Registrations.Count(r => r.Status == RegistrationStatus.Confirmed),
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return NotFound();
        }

        var totalPages = Math.Max(1, (int)Math.Ceiling(row.ConfirmedCount / (double)PageSize));
        page = Math.Clamp(page, 1, totalPages);

        var participants = await db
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

        return View(
            new EventParticipantsViewModel(
                row.EventId,
                row.Title,
                row.Capacity,
                row.ConfirmedCount,
                EventCapacityCalculator.RemainingSeats(row.Capacity, row.ConfirmedCount),
                participants,
                page,
                totalPages
            )
        );
    }

    [HttpGet("/Organizations/Logo")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> Logo(CancellationToken cancellationToken)
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        return user is not null && TryGetManageableOrganizationId(user, out var id)
            ? images.Organization(id).Read()
            : NotFound();
    }

    [HttpPost("/Organizations/Logo")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(PosterStorage.MaxRequestBytes)]
    public async Task<IActionResult> Logo(IFormFile? image, bool remove, CancellationToken cancellationToken)
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null || !TryGetManageableOrganizationId(user, out var id))
        {
            return Forbid();
        }
        var error = await images.Organization(id).UpdateAsync(image, remove, cancellationToken);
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

        if (!TryGetManageableOrganizationId(user, out var targetId))
        {
            TempData["ErrorMessage"] =
                user.Organization?.Status == OrganizationStatus.Suspended
                    ? "Suspended organizations cannot edit their profile."
                    : "Your account is not linked to an organization.";
            return RedirectToAction(nameof(Manage));
        }

        var organization = await db
            .Organizations.AsNoTracking()
            .SingleOrDefaultAsync(o => o.OrganizationId == targetId, cancellationToken);
        if (organization is null)
        {
            TempData["ErrorMessage"] = "Organization not found.";
            return RedirectToAction(nameof(Manage));
        }

        return View(ToProfileInputModel(organization));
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

        if (!TryGetManageableOrganizationId(user, out var organizationId))
        {
            TempData["ErrorMessage"] =
                user.Organization?.Status == OrganizationStatus.Suspended
                    ? "Suspended organizations cannot edit their profile."
                    : "Your account is not linked to an organization.";
            return RedirectToAction(nameof(Manage));
        }

        input.OrganizationId = organizationId;

        var organization = await db.Organizations.SingleOrDefaultAsync(
            o => o.OrganizationId == input.OrganizationId,
            cancellationToken
        );
        if (organization is null)
        {
            TempData["ErrorMessage"] = "Organization not found.";
            return View(input);
        }

        input.Status = organization.Status;
        await ValidateProfileInputAsync(input, cancellationToken);
        if (!ModelState.IsValid)
        {
            return View(input);
        }

        organization.Name = input.Name.Trim();
        organization.ShortCode = input.ShortCode.Trim();
        organization.Description = input.Description.Trim();
        organization.ContactEmail = string.IsNullOrWhiteSpace(input.ContactEmail) ? null : input.ContactEmail.Trim();

        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(nameof(input.ShortCode), "Short code is already in use.");
            return View(input);
        }

        cache.Remove(CacheKeys.VerifiedOrganizations);
        await outputCache.EvictByTagAsync("public-events", cancellationToken);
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

    private static bool TryGetManageableOrganizationId(ApplicationUser user, out int organizationId)
    {
        if (user.OrganizationId is { } orgId && user.Organization?.Status != OrganizationStatus.Suspended)
        {
            organizationId = orgId;
            return true;
        }

        organizationId = 0;
        return false;
    }

    private async Task<Event?> FindEditableEventAsync(int id, ApplicationUser user, CancellationToken cancellationToken)
    {
        var evt = await db.Events.SingleOrDefaultAsync(e => e.EventId == id, cancellationToken);
        if (evt is null)
        {
            return null;
        }

        if (
            user.OrganizationId is null
            || user.Organization?.Status == OrganizationStatus.Suspended
            || evt.OrganizationId != user.OrganizationId.Value
        )
        {
            return null;
        }

        if (evt.Status is not EventStatus.Draft and not EventStatus.Rejected)
        {
            return null;
        }

        return evt;
    }

    private static bool CanAccessOrganization(ApplicationUser user, int organizationId) =>
        user.OrganizationId is { } linkedOrganizationId
        && linkedOrganizationId == organizationId
        && user.Organization?.Status != OrganizationStatus.Suspended;

    private async Task ValidateProfileInputAsync(
        OrganizationProfileInputModel input,
        CancellationToken cancellationToken
    )
    {
        if (string.IsNullOrWhiteSpace(input.ShortCode))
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

    private Task ValidateEventInputAsync(OrganizationEventInputModel input)
    {
        if (input.Category is not { } cat || !Enum.IsDefined(cat))
        {
            ModelState.AddModelError(nameof(input.Category), "Select a valid category.");
        }

        if (input.EventType is not { } et || !Enum.IsDefined(et))
        {
            ModelState.AddModelError(nameof(input.EventType), "Select a valid event type.");
        }

        if (input.Title?.Trim().Length is not >= 3)
        {
            ModelState.AddModelError(nameof(input.Title), "Title must be at least 3 characters.");
        }

        if (input.Description?.Trim().Length is not >= 10)
        {
            ModelState.AddModelError(nameof(input.Description), "Description must be at least 10 characters.");
        }

        if (input.Venue?.Trim().Length is not >= 2)
        {
            ModelState.AddModelError(nameof(input.Venue), "Venue must be at least 2 characters.");
        }

        if (input.StartDateLocal is null || input.EndDateLocal is null || input.RegistrationDeadlineLocal is null)
        {
            return Task.CompletedTask;
        }

        var startUtc = ToUtc(input.StartDateLocal.Value);
        var endUtc = ToUtc(input.EndDateLocal.Value);
        var deadlineUtc = ToUtc(input.RegistrationDeadlineLocal.Value);

        if (endUtc <= startUtc)
        {
            ModelState.AddModelError(nameof(input.EndDateLocal), "End date must be after start date.");
        }

        if (deadlineUtc > startUtc)
        {
            ModelState.AddModelError(
                nameof(input.RegistrationDeadlineLocal),
                "Registration deadline must be on or before the start date."
            );
        }

        if (input.Capacity < 1)
        {
            ModelState.AddModelError(nameof(input.Capacity), "Capacity must be at least 1.");
        }

        if (!string.IsNullOrWhiteSpace(input.VenueMapUrl))
        {
            var trimmed = input.VenueMapUrl.Trim();
            if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
            {
                ModelState.AddModelError(nameof(input.VenueMapUrl), "Venue map URL must be a valid https:// URL.");
            }
        }

        return Task.CompletedTask;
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

    private static DateTime ToUtc(DateTime philippineLocal)
    {
        var utc = DateTime.SpecifyKind(philippineLocal, DateTimeKind.Unspecified) - PhilippineTime.Offset;
        return DateTime.SpecifyKind(utc, DateTimeKind.Utc);
    }

    private static DateTime ToPhilippineLocal(DateTime utc) =>
        DateTime.SpecifyKind(
            PhilippineTime.ToLocal(DateTime.SpecifyKind(utc, DateTimeKind.Utc)),
            DateTimeKind.Unspecified
        );

    private static OrganizationEventInputModel ToInputModel(Event evt) =>
        new()
        {
            EventId = evt.EventId,
            Title = evt.Title,
            Description = evt.Description,
            Category = evt.Category,
            EventType = evt.EventType,
            StartDateLocal = ToPhilippineLocal(evt.StartDateUtc),
            EndDateLocal = ToPhilippineLocal(evt.EndDateUtc),
            RegistrationDeadlineLocal = ToPhilippineLocal(evt.RegistrationDeadlineUtc),
            Venue = evt.Venue,
            VenueMapUrl = evt.VenueMapUrl,
            Capacity = evt.Capacity,
            ExistingPosterPath = evt.PosterPath,
        };
}
