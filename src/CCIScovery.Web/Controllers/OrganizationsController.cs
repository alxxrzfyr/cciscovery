using System.Globalization;
using CCIScovery.Web.Data;
using CCIScovery.Web.Helpers;
using CCIScovery.Web.Models;
using CCIScovery.Web.Models.Enums;
using CCIScovery.Web.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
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
