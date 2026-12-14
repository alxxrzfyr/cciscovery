using System.Globalization;
using CCIScovery.Web.Data;
using CCIScovery.Web.Helpers;
using CCIScovery.Web.Models;
using CCIScovery.Web.Models.Enums;
using CCIScovery.Web.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace CCIScovery.Web.Controllers;

[Authorize(Policy = AppPolicies.RequireStudent)]
public sealed class BookmarksController(
    AppDbContext db,
    UserManager<ApplicationUser> users,
    TimeProvider clock,
    LiveUpdateTracker liveUpdates
) : Controller
{
    private const int PageSize = 12;

    [HttpGet]
    public async Task<IActionResult> Mine([FromQuery] int page, CancellationToken cancellationToken)
    {
        if (!int.TryParse(users.GetUserId(User), NumberStyles.Integer, CultureInfo.InvariantCulture, out var userId))
        {
            return Challenge();
        }

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var query = db
            .Bookmarks.AsNoTracking()
            .Where(b => b.UserId == userId && b.Event.Status == EventStatus.Approved);
        var count = await query.CountAsync(cancellationToken);
        var totalPages = Math.Max(1, (int)Math.Ceiling(count / (double)PageSize));
        page = Math.Clamp(page, 1, totalPages);
        var bookmarks =
            count == 0
                ? []
                : await query
                    .OrderBy(b => b.Event.EndDateUtc < nowUtc ? 1 : 0)
                    .ThenBy(b => b.Event.StartDateUtc)
                    .ThenBy(b => b.EventId)
                    .Skip((page - 1) * PageSize)
                    .Take(PageSize)
                    .Select(b => new BookmarkedEventItemViewModel(
                        b.EventId,
                        b.Event.Title,
                        b.Event.Organization.ShortCode,
                        b.Event.Category,
                        b.Event.StartDateUtc,
                        b.Event.EndDateUtc,
                        b.Event.Venue,
                        b.Event.Capacity,
                        b.Event.Registrations.Count(r => r.Status == RegistrationStatus.Confirmed),
                        b.CreatedAtUtc,
                        b.Event.PosterPath,
                        b.Event.RegistrationDeadlineUtc
                    ))
                    .ToListAsync(cancellationToken);

        ViewData["Page"] = page;
        ViewData["TotalPages"] = totalPages;
        return View(new MyBookmarksViewModel { Bookmarks = bookmarks });
    }

    [HttpGet("/Schedule")]
    public async Task<IActionResult> Schedule([FromQuery] int page, CancellationToken cancellationToken)
    {
        if (!int.TryParse(users.GetUserId(User), NumberStyles.Integer, CultureInfo.InvariantCulture, out var userId))
        {
            return Challenge();
        }

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        // Seek from the student's own Registrations & Bookmarks via (UserId, EventId) indexes rather than scanning all events.
        var registeredRows = await db
            .Registrations.AsNoTracking()
            .Where(r =>
                r.UserId == userId
                && r.Status == RegistrationStatus.Confirmed
                && r.Event.Status == EventStatus.Approved
                && r.Event.EndDateUtc >= nowUtc
            )
            .OrderBy(r => r.Event.StartDateUtc)
            .ThenBy(r => r.EventId)
            .Select(r => new
            {
                r.EventId,
                r.Event.Title,
                OrganizationShortCode = r.Event.Organization.ShortCode,
                r.Event.StartDateUtc,
                r.Event.EndDateUtc,
                r.Event.Venue,
                r.Event.PosterPath,
            })
            .ToListAsync(cancellationToken);

        var bookmarkedRows = await db
            .Bookmarks.AsNoTracking()
            .Where(b => b.UserId == userId && b.Event.Status == EventStatus.Approved && b.Event.EndDateUtc >= nowUtc)
            .OrderBy(b => b.Event.StartDateUtc)
            .ThenBy(b => b.EventId)
            .Select(b => new
            {
                b.EventId,
                b.Event.Title,
                OrganizationShortCode = b.Event.Organization.ShortCode,
                b.Event.StartDateUtc,
                b.Event.EndDateUtc,
                b.Event.Venue,
                b.Event.PosterPath,
            })
            .ToListAsync(cancellationToken);

        var registeredIds = registeredRows.Select(r => r.EventId).ToHashSet();
        var bookmarkedIds = bookmarkedRows.Select(b => b.EventId).ToHashSet();

        var schedule = registeredRows
            .Concat(bookmarkedRows)
            .GroupBy(x => x.EventId)
            .Select(g => g.First())
            .OrderBy(e => e.StartDateUtc)
            .ThenBy(e => e.EventId)
            .Select(e => new ScheduleItemViewModel(
                e.EventId,
                e.Title,
                e.OrganizationShortCode,
                e.StartDateUtc,
                e.EndDateUtc,
                e.Venue,
                registeredIds.Contains(e.EventId),
                bookmarkedIds.Contains(e.EventId),
                false,
                Array.Empty<string>(),
                e.PosterPath
            ))
            .ToList();

        var totalPages = Math.Max(1, (int)Math.Ceiling(schedule.Count / (double)PageSize));
        page = Math.Clamp(page, 1, totalPages);
        var items = schedule
            .Skip((page - 1) * PageSize)
            .Take(PageSize)
            .Select(item =>
            {
                // A conflict can involve an event shown on a different page.
                var titles = ScheduleConflictDetector.FindConflictingEventTitles(item, schedule);
                return item with { HasConflict = titles.Count > 0, ConflictingEventTitles = titles };
            })
            .ToList();

        ViewData["Page"] = page;
        ViewData["TotalPages"] = totalPages;
        return View(new PersonalScheduleViewModel { Items = items });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting("registration-write")]
    public async Task<IActionResult> Toggle(int eventId, string? returnUrl, CancellationToken cancellationToken)
    {
        if (!int.TryParse(users.GetUserId(User), NumberStyles.Integer, CultureInfo.InvariantCulture, out var userId))
        {
            return Challenge();
        }

        var evt = await db
            .Events.AsNoTracking()
            .Where(e => e.EventId == eventId && e.Status == EventStatus.Approved)
            .Select(e => new { e.EndDateUtc, OrganizationStatus = e.Organization.Status })
            .SingleOrDefaultAsync(cancellationToken);
        if (evt is null)
        {
            return NotFound();
        }

        var ownBookmarks = db.Bookmarks.Where(b => b.EventId == eventId && b.UserId == userId);
        var bookmark = await ownBookmarks.SingleOrDefaultAsync(cancellationToken);
        if (bookmark is null)
        {
            if (evt.OrganizationStatus == OrganizationStatus.Suspended)
            {
                return NotFound();
            }

            var nowUtc = clock.GetUtcNow().UtcDateTime;
            if (evt.EndDateUtc <= nowUtc)
            {
                TempData["ErrorMessage"] = "Past events cannot be bookmarked.";
                return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(Mine));
            }

            db.Bookmarks.Add(
                new Bookmark
                {
                    EventId = eventId,
                    UserId = userId,
                    CreatedAtUtc = nowUtc,
                }
            );
        }
        else
        {
            db.Bookmarks.Remove(bookmark);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            liveUpdates.NotifyUserChanged(userId);
            TempData["SuccessMessage"] = bookmark is null ? "Event bookmarked." : "Bookmark removed.";
        }
        catch (DbUpdateConcurrencyException) when (bookmark is not null)
        {
            TempData["InfoMessage"] = "The bookmark was already removed.";
        }
        catch (DbUpdateException) when (bookmark is null)
        {
            // A concurrent insert may already have saved the bookmark for this student.
            if (!await ownBookmarks.AsNoTracking().AnyAsync(cancellationToken))
            {
                throw;
            }

            TempData["InfoMessage"] = "This event is already bookmarked.";
        }

        return Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : RedirectToAction(nameof(Mine));
    }
}
