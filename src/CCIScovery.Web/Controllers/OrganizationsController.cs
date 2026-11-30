using System.Globalization;
using CCIScovery.Web.Data;
using CCIScovery.Web.Helpers;
using CCIScovery.Web.Models;
using CCIScovery.Web.Models.Enums;
using CCIScovery.Web.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;

namespace CCIScovery.Web.Controllers;

[Authorize(Policy = AppPolicies.RequireOrganizerOrAdmin)]
public sealed class OrganizationsController(AppDbContext db, UserManager<ApplicationUser> users, TimeProvider clock)
    : Controller
{
    public async Task<IActionResult> Manage(CancellationToken cancellationToken)
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null)
        {
            return Challenge();
        }

        var isAdmin = User.IsInRole(AppRoles.Administrator);
        var query = db.Events.AsNoTracking().AsQueryable();
        if (!isAdmin)
        {
            if (user.OrganizationId is null)
            {
                return Forbid();
            }

            query = query.Where(e => e.OrganizationId == user.OrganizationId.Value);
        }

        var events = await query
            .OrderByDescending(e => e.CreatedAtUtc)
            .ThenBy(e => e.EventId)
            .Select(e => new OrganizerEventRowViewModel(
                e.EventId,
                e.Title,
                e.Status,
                e.StartDateUtc,
                e.Capacity,
                e.Registrations.Count(r => r.Status == RegistrationStatus.Confirmed)
            ))
            .ToListAsync(cancellationToken);

        OrganizationStatus? orgStatus = null;
        string? orgName = user.Organization?.Name;
        if (user.OrganizationId is { } orgId)
        {
            var org = await db
                .Organizations.AsNoTracking()
                .Where(o => o.OrganizationId == orgId)
                .Select(o => new { o.Name, o.Status })
                .SingleOrDefaultAsync(cancellationToken);
            orgName = org?.Name ?? orgName;
            orgStatus = org?.Status;
        }

        return View(new OrganizerWorkspaceViewModel(user.FullName, orgName, orgStatus, events));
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

        await ValidateEventInputAsync(input, organizationId, null, cancellationToken);
        if (!ModelState.IsValid)
        {
            return View(input);
        }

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
            Status = EventStatus.Draft,
            CreatedAtUtc = nowUtc,
        };

        db.Events.Add(evt);
        await db.SaveChangesAsync(cancellationToken);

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

        await ValidateEventInputAsync(input, evt.OrganizationId, evt.EventId, cancellationToken);
        if (!ModelState.IsValid)
        {
            input.EventId = id;
            return View(input);
        }

        evt.Title = input.Title.Trim();
        evt.Description = input.Description.Trim();
        evt.Category = input.Category!.Value;
        evt.EventType = input.EventType!.Value;
        evt.StartDateUtc = ToUtc(input.StartDateLocal!.Value);
        evt.EndDateUtc = ToUtc(input.EndDateLocal!.Value);
        evt.RegistrationDeadlineUtc = ToUtc(input.RegistrationDeadlineLocal!.Value);
        evt.Venue = input.Venue.Trim();
        evt.VenueMapUrl = string.IsNullOrWhiteSpace(input.VenueMapUrl) ? null : input.VenueMapUrl.Trim();
        evt.Capacity = input.Capacity;
        evt.UpdatedAtUtc = clock.GetUtcNow().UtcDateTime;

        await db.SaveChangesAsync(cancellationToken);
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

        evt.Status = EventStatus.PendingApproval;
        evt.UpdatedAtUtc = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(cancellationToken);

        TempData["SuccessMessage"] = "Event submitted for approval.";
        return RedirectToAction(nameof(Manage));
    }

    [HttpGet("/Organizations/Events/Participants/{id:int}")]
    public async Task<IActionResult> Participants(int id, CancellationToken cancellationToken)
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null)
        {
            return Challenge();
        }

        var query = db.Events.AsNoTracking().AsQueryable();
        if (!User.IsInRole(AppRoles.Administrator))
        {
            if (user.OrganizationId is null)
            {
                return NotFound();
            }

            query = query.Where(e => e.OrganizationId == user.OrganizationId.Value);
        }

        var row = await query
            .Where(e => e.EventId == id)
            .Select(e => new
            {
                e.EventId,
                e.Title,
                e.Capacity,
                ConfirmedCount = e.Registrations.Count(r => r.Status == RegistrationStatus.Confirmed),
                Participants = e
                    .Registrations.Where(r => r.Status == RegistrationStatus.Confirmed)
                    .OrderBy(r => r.RegisteredAtUtc)
                    .ThenBy(r => r.RegistrationId)
                    .Select(r => new EventParticipantRowViewModel(
                        r.RegistrationId,
                        r.User.FullName,
                        r.User.StudentNumber,
                        r.User.ProgramCode,
                        r.AttendanceStatus,
                        r.RegisteredAtUtc
                    ))
                    .ToList(),
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return NotFound();
        }

        return View(
            new EventParticipantsViewModel(
                row.EventId,
                row.Title,
                row.Capacity,
                row.ConfirmedCount,
                EventCapacityCalculator.RemainingSeats(row.Capacity, row.ConfirmedCount),
                row.Participants
            )
        );
    }

    [HttpGet("/Organizations/Profile")]
    public async Task<IActionResult> Profile(int? organizationId, CancellationToken cancellationToken)
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null)
        {
            return Challenge();
        }

        var isAdmin = User.IsInRole(AppRoles.Administrator);
        int? targetId = isAdmin ? organizationId : user.OrganizationId;
        if (targetId is null)
        {
            if (!isAdmin)
            {
                TempData["ErrorMessage"] = "Your account is not linked to an organization.";
                return RedirectToAction(nameof(Manage));
            }

            targetId = await db
                .Organizations.AsNoTracking()
                .OrderBy(o => o.Name)
                .ThenBy(o => o.OrganizationId)
                .Select(o => (int?)o.OrganizationId)
                .FirstOrDefaultAsync(cancellationToken);
        }

        if (targetId is null)
        {
            TempData["ErrorMessage"] = "No organization profile is available.";
            return RedirectToAction(nameof(Manage));
        }

        var organization = await db
            .Organizations.AsNoTracking()
            .SingleOrDefaultAsync(o => o.OrganizationId == targetId.Value, cancellationToken);
        if (organization is null)
        {
            TempData["ErrorMessage"] = "Organization not found.";
            return RedirectToAction(nameof(Manage));
        }

        await LoadProfileOptionsAsync(isAdmin, targetId, cancellationToken);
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

        var isAdmin = User.IsInRole(AppRoles.Administrator);
        if (!isAdmin)
        {
            if (user.OrganizationId is null)
            {
                TempData["ErrorMessage"] = "Your account is not linked to an organization.";
                return RedirectToAction(nameof(Manage));
            }

            input.OrganizationId = user.OrganizationId.Value;
        }

        var organization = await db.Organizations.SingleOrDefaultAsync(
            o => o.OrganizationId == input.OrganizationId,
            cancellationToken
        );
        if (organization is null)
        {
            TempData["ErrorMessage"] = "Organization not found.";
            await LoadProfileOptionsAsync(isAdmin, input.OrganizationId, cancellationToken);
            return View(input);
        }

        input.Status = organization.Status;
        await ValidateProfileInputAsync(input, cancellationToken);
        if (!ModelState.IsValid)
        {
            await LoadProfileOptionsAsync(isAdmin, input.OrganizationId, cancellationToken);
            return View(input);
        }

        organization.Name = input.Name.Trim();
        organization.ShortCode = input.ShortCode.Trim();
        organization.Description = input.Description.Trim();
        organization.ContactEmail = string.IsNullOrWhiteSpace(input.ContactEmail) ? null : input.ContactEmail.Trim();

        await db.SaveChangesAsync(cancellationToken);
        TempData["SuccessMessage"] = "Organization profile updated.";
        return RedirectToAction(
            nameof(Profile),
            new { organizationId = isAdmin ? organization.OrganizationId : (int?)null }
        );
    }

    private async Task<ApplicationUser?> GetCurrentUserAsync(CancellationToken cancellationToken)
    {
        var rawUserId = users.GetUserId(User);
        if (!int.TryParse(rawUserId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var userId))
        {
            return null;
        }

        return await db.Users.Include(u => u.Organization).SingleOrDefaultAsync(u => u.Id == userId, cancellationToken);
    }

    private static bool TryGetManageableOrganizationId(ApplicationUser user, out int organizationId)
    {
        if (user.OrganizationId is { } orgId)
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

        var isAdmin = User.IsInRole(AppRoles.Administrator);
        if (!isAdmin)
        {
            if (user.OrganizationId is null || evt.OrganizationId != user.OrganizationId.Value)
            {
                return null;
            }
        }

        if (evt.Status is not EventStatus.Draft and not EventStatus.Rejected)
        {
            return null;
        }

        return evt;
    }

    private bool CanAccessOrganization(ApplicationUser user, int organizationId) =>
        User.IsInRole(AppRoles.Administrator)
        || (user.OrganizationId is { } linkedOrganizationId && linkedOrganizationId == organizationId);

    private async Task LoadProfileOptionsAsync(
        bool isAdmin,
        int? selectedOrganizationId,
        CancellationToken cancellationToken
    )
    {
        ViewData["OrganizationOptions"] = isAdmin
            ? await db
                .Organizations.AsNoTracking()
                .OrderBy(o => o.Name)
                .ThenBy(o => o.OrganizationId)
                .Select(o => new SelectListItem(o.Name, o.OrganizationId.ToString(CultureInfo.InvariantCulture))
                {
                    Selected = selectedOrganizationId.HasValue && o.OrganizationId == selectedOrganizationId.Value,
                })
                .ToListAsync(cancellationToken)
            : [];
    }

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

    private async Task ValidateEventInputAsync(
        OrganizationEventInputModel input,
        int organizationId,
        int? eventId,
        CancellationToken cancellationToken
    )
    {
        if (input.StartDateLocal is null || input.EndDateLocal is null || input.RegistrationDeadlineLocal is null)
        {
            return;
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

        var orgExists = await db
            .Organizations.AsNoTracking()
            .AnyAsync(o => o.OrganizationId == organizationId, cancellationToken);
        if (!orgExists)
        {
            ModelState.AddModelError(string.Empty, "Organization not found.");
        }

        if (eventId.HasValue)
        {
            var exists = await db.Events.AsNoTracking().AnyAsync(e => e.EventId == eventId.Value, cancellationToken);
            if (!exists)
            {
                ModelState.AddModelError(string.Empty, "Event not found.");
            }
        }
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
        };
}
