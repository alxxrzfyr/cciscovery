using System.Globalization;
using CCIScovery.Web.Data;
using CCIScovery.Web.Models;
using CCIScovery.Web.Models.Enums;
using CCIScovery.Web.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CCIScovery.Web.Controllers;

[Authorize(Policy = AppPolicies.RequireStudent)]
public sealed class BookmarksController(AppDbContext db, UserManager<ApplicationUser> users, TimeProvider clock)
    : Controller
{
    private const int PageSize = 12;

    [HttpGet]
    public async Task<IActionResult> Mine([FromQuery] int page, CancellationToken cancellationToken)
    {
        if (!int.TryParse(users.GetUserId(User), NumberStyles.Integer, CultureInfo.InvariantCulture, out var userId))
        {
            return Challenge();
        }

        var query = db
            .Bookmarks.AsNoTracking()
            .Where(b => b.UserId == userId && b.Event.Status == EventStatus.Approved);
        var count = await query.CountAsync(cancellationToken);
        var totalPages = Math.Max(1, (int)Math.Ceiling(count / (double)PageSize));
        page = Math.Clamp(page, 1, totalPages);
        var bookmarks = await query
            .OrderBy(b => b.Event.StartDateUtc)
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
                b.CreatedAtUtc
            ))
            .ToListAsync(cancellationToken);

        ViewData["Page"] = page;
        ViewData["TotalPages"] = totalPages;
        return View(new MyBookmarksViewModel { Bookmarks = bookmarks });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Toggle(int eventId, string? returnUrl, CancellationToken cancellationToken)
    {
        if (!int.TryParse(users.GetUserId(User), NumberStyles.Integer, CultureInfo.InvariantCulture, out var userId))
        {
            return Challenge();
        }

        if (
            !await db
                .Events.AsNoTracking()
                .AnyAsync(e => e.EventId == eventId && e.Status == EventStatus.Approved, cancellationToken)
        )
        {
            return NotFound();
        }

        var ownBookmarks = db.Bookmarks.Where(b => b.EventId == eventId && b.UserId == userId);
        var bookmark = await ownBookmarks.SingleOrDefaultAsync(cancellationToken);
        if (bookmark is null)
        {
            db.Bookmarks.Add(
                new Bookmark
                {
                    EventId = eventId,
                    UserId = userId,
                    CreatedAtUtc = clock.GetUtcNow().UtcDateTime,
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
