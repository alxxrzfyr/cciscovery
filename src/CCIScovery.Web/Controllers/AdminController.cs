using CCIScovery.Web.Data;
using CCIScovery.Web.Models.Enums;
using CCIScovery.Web.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CCIScovery.Web.Controllers;

[Authorize(Policy = AppPolicies.RequireAdministrator)]
public sealed partial class AdminController(AppDbContext db, TimeProvider clock, ILogger<AdminController> logger)
    : Controller
{
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var model = new AdminDashboardViewModel(
            await db.Organizations.CountAsync(cancellationToken),
            await db.Organizations.CountAsync(o => o.Status == OrganizationStatus.Pending, cancellationToken),
            await db.Events.CountAsync(e => e.Status == EventStatus.PendingApproval, cancellationToken),
            await db.Events.CountAsync(e => e.Status == EventStatus.Approved, cancellationToken),
            await db.Users.CountAsync(cancellationToken)
        );
        return View(model);
    }

    [HttpGet("/Admin/Events/Pending")]
    public async Task<IActionResult> PendingEvents(CancellationToken cancellationToken)
    {
        var events = await db
            .Events.AsNoTracking()
            .Where(e => e.Status == EventStatus.PendingApproval)
            .OrderBy(e => e.StartDateUtc)
            .ThenBy(e => e.EventId)
            .Select(e => new PendingEventModerationItemViewModel(
                e.EventId,
                e.Title,
                e.Organization.Name,
                e.Organization.ShortCode,
                e.Category,
                e.StartDateUtc,
                e.EndDateUtc,
                e.Capacity,
                e.Venue
            ))
            .ToListAsync(cancellationToken);

        return View(new AdminPendingEventsViewModel { Events = events });
    }

    [HttpPost("/Admin/Events/Approve/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Approve(int id, CancellationToken cancellationToken)
    {
        var evt = await db.Events.SingleOrDefaultAsync(e => e.EventId == id, cancellationToken);
        if (evt is null)
        {
            return NotFound();
        }

        if (evt.Status != EventStatus.PendingApproval)
        {
            TempData["ErrorMessage"] = "Only events awaiting approval can be approved.";
            return RedirectToAction(nameof(PendingEvents));
        }

        evt.Status = EventStatus.Approved;
        evt.UpdatedAtUtc = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(cancellationToken);

        LogEventApproved(logger, id);
        TempData["SuccessMessage"] = "Event approved.";
        return RedirectToAction(nameof(PendingEvents));
    }

    [HttpPost("/Admin/Events/Return/{id:int}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Return(int id, string? reason, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(reason))
        {
            TempData["ErrorMessage"] = "A return reason is required.";
            return RedirectToAction(nameof(PendingEvents));
        }

        var trimmedReason = reason.Trim();
        if (trimmedReason.Length > 1000)
        {
            TempData["ErrorMessage"] = "Return reason is too long.";
            return RedirectToAction(nameof(PendingEvents));
        }

        var evt = await db.Events.SingleOrDefaultAsync(e => e.EventId == id, cancellationToken);
        if (evt is null)
        {
            return NotFound();
        }

        if (evt.Status != EventStatus.PendingApproval)
        {
            TempData["ErrorMessage"] = "Only events awaiting approval can be returned.";
            return RedirectToAction(nameof(PendingEvents));
        }

        evt.Status = EventStatus.Rejected;
        evt.UpdatedAtUtc = clock.GetUtcNow().UtcDateTime;
        await db.SaveChangesAsync(cancellationToken);

        LogEventReturned(logger, id, trimmedReason);
        TempData["InfoMessage"] = "Event returned to the organization.";
        return RedirectToAction(nameof(PendingEvents));
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Event {ModeratedEventId} approved by administrator")]
    private static partial void LogEventApproved(ILogger logger, int moderatedEventId);

    [LoggerMessage(
        Level = LogLevel.Information,
        Message = "Event {ModeratedEventId} returned by administrator with reason: {Reason}"
    )]
    private static partial void LogEventReturned(ILogger logger, int moderatedEventId, string reason);
}
