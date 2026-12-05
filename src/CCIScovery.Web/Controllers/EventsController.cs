using System.Globalization;
using System.Security.Claims;
using CCIScovery.Web.Data;
using CCIScovery.Web.Helpers;
using CCIScovery.Web.Models.Enums;
using CCIScovery.Web.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace CCIScovery.Web.Controllers;

[AllowAnonymous]
public sealed class EventsController(AppDbContext db, TimeProvider clock) : Controller
{
    public const int PageSize = 12;

    [EnableRateLimiting("search")]
    public async Task<IActionResult> Index(
        [FromQuery] EventSearchCriteria criteria,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(criteria);

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var query = db.Events.AsNoTracking().Where(e => e.Status == EventStatus.Approved && e.EndDateUtc >= nowUtc);

        if (!string.IsNullOrWhiteSpace(criteria.Search))
        {
            // SQL LIKE with escaped wildcards is case-insensitive on both SQL Server (CI collation) and SQLite (ASCII).
            var pattern = $"%{EscapeLikePattern(criteria.Search.Trim())}%";
            query = query.Where(e =>
                EF.Functions.Like(e.Title, pattern, "\\")
                || EF.Functions.Like(e.Description, pattern, "\\")
                || EF.Functions.Like(e.Venue, pattern, "\\")
                || EF.Functions.Like(e.Organization.Name, pattern, "\\")
                || EF.Functions.Like(e.Organization.ShortCode, pattern, "\\")
            );
        }

        if (criteria.OrganizationId is { } organizationId)
        {
            query = query.Where(e => e.OrganizationId == organizationId);
        }

        if (criteria.Category is { } category)
        {
            query = query.Where(e => e.Category == category);
        }

        if (criteria.EventType is { } eventType)
        {
            query = query.Where(e => e.EventType == eventType);
        }

        if (criteria.DateFrom is { } from)
        {
            var fromUtc = ToUtcStartOfDay(from);
            query = query.Where(e => e.StartDateUtc >= fromUtc);
        }

        if (criteria.DateTo is { } to)
        {
            var startOfToUtc = ToUtcStartOfDay(to);
            var beforeUtc = startOfToUtc <= DateTime.MaxValue.AddDays(-1) ? startOfToUtc.AddDays(1) : DateTime.MaxValue;
            query = query.Where(e => e.StartDateUtc < beforeUtc);
        }

        var totalCount = await query.CountAsync(cancellationToken);
        var totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)PageSize));
        var page = Math.Clamp(criteria.Page, 1, totalPages);

        var events = await query
            .OrderBy(e => e.StartDateUtc)
            .ThenBy(e => e.EventId)
            .Skip((page - 1) * PageSize)
            .Take(PageSize)
            .Select(e => new EventCardViewModel(
                e.EventId,
                e.Title,
                e.Organization.Name,
                e.Organization.ShortCode,
                e.Category,
                e.EventType,
                e.StartDateUtc,
                e.EndDateUtc,
                e.Venue,
                e.Capacity,
                e.Registrations.Count(r => r.Status == RegistrationStatus.Confirmed)
            ))
            .ToListAsync(cancellationToken);

        var organizations = await db
            .Organizations.AsNoTracking()
            .Where(o => o.Status == OrganizationStatus.Verified)
            .OrderBy(o => o.Name)
            .Select(o => new OrganizationOption(o.OrganizationId, o.Name, o.ShortCode))
            .ToListAsync(cancellationToken);

        return View(
            new EventListViewModel
            {
                Events = events,
                Criteria = criteria,
                Organizations = organizations,
                TotalCount = totalCount,
                Page = page,
                TotalPages = totalPages,
            }
        );
    }

    [HttpGet("Events/Details/{id:int}")]
    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;

        var row = await db
            .Events.AsNoTracking()
            .Where(e => e.EventId == id && e.Status == EventStatus.Approved)
            .Select(e => new
            {
                e.EventId,
                e.Title,
                e.Description,
                OrganizationName = e.Organization.Name,
                OrganizationShortCode = e.Organization.ShortCode,
                e.Category,
                e.EventType,
                e.StartDateUtc,
                e.EndDateUtc,
                e.RegistrationDeadlineUtc,
                e.Venue,
                e.VenueMapUrl,
                e.Capacity,
                e.Status,
                Confirmed = e.Registrations.Count(r => r.Status == RegistrationStatus.Confirmed),
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return NotFound();
        }

        int? registrationId = null;
        var isBookmarked = false;
        if (
            User.IsInRole(AppRoles.Student)
            && int.TryParse(
                User.FindFirstValue(ClaimTypes.NameIdentifier),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var userId
            )
        )
        {
            registrationId = await db
                .Registrations.AsNoTracking()
                .Where(r => r.EventId == id && r.UserId == userId && r.Status == RegistrationStatus.Confirmed)
                .Select(r => (int?)r.RegistrationId)
                .SingleOrDefaultAsync(cancellationToken);
            isBookmarked = await db
                .Bookmarks.AsNoTracking()
                .AnyAsync(b => b.EventId == id && b.UserId == userId, cancellationToken);
        }

        return View(
            new EventDetailViewModel
            {
                EventId = row.EventId,
                Title = row.Title,
                Description = row.Description,
                OrganizationName = row.OrganizationName,
                OrganizationShortCode = row.OrganizationShortCode,
                Category = row.Category,
                EventType = row.EventType,
                StartDateUtc = row.StartDateUtc,
                EndDateUtc = row.EndDateUtc,
                RegistrationDeadlineUtc = row.RegistrationDeadlineUtc,
                Venue = row.Venue,
                VenueMapUrl = row.VenueMapUrl,
                Capacity = row.Capacity,
                ConfirmedRegistrations = row.Confirmed,
                IsRegistered = registrationId.HasValue,
                CurrentRegistrationId = registrationId,
                IsBookmarked = isBookmarked,
                RegistrationOpen = EventCapacityCalculator.IsRegistrationOpen(
                    row.Status,
                    row.RegistrationDeadlineUtc,
                    row.Capacity,
                    row.Confirmed,
                    nowUtc
                ),
            }
        );
    }

    private static string EscapeLikePattern(string value) =>
        value
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal)
            .Replace("[", "\\[", StringComparison.Ordinal);

    // Filter dates are entered in Philippine time; convert the start of that local day to UTC safely at min bounds.
    private static DateTime ToUtcStartOfDay(DateOnly date)
    {
        var local = date.ToDateTime(TimeOnly.MinValue);
        var utc =
            local >= DateTime.MinValue + PhilippineTime.Offset ? local - PhilippineTime.Offset : DateTime.MinValue;
        return DateTime.SpecifyKind(utc, DateTimeKind.Utc);
    }
}
