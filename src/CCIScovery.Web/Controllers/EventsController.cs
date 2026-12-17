using System.Globalization;
using System.Security.Claims;
using CCIScovery.Web.Data;
using CCIScovery.Web.Helpers;
using CCIScovery.Web.Models.Enums;
using CCIScovery.Web.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OutputCaching;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace CCIScovery.Web.Controllers;

[AllowAnonymous]
public sealed class EventsController(AppDbContext db, TimeProvider clock, IMemoryCache cache) : Controller
{
    public const int PageSize = 12;
    private const int MaxSearchLength = 100;

    [HttpGet("/")]
    [HttpGet("/Events", Name = "EventsIndex")]
    [OutputCache(PolicyName = "PublicAnonymous")]
    [EnableRateLimiting("search")]
    public async Task<IActionResult> Index(
        [FromQuery] EventSearchCriteria criteria,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(criteria);

        if (HttpContext.Request.Path == "/" && User.Identity?.IsAuthenticated == true)
        {
            if (User.IsInRole(AppRoles.Administrator))
            {
                return RedirectToAction("Index", "Admin");
            }

            if (User.IsInRole(AppRoles.Organization))
            {
                return RedirectToAction("Manage", "Organizations");
            }

            if (User.IsInRole(AppRoles.Student) && !HttpContext.Request.QueryString.HasValue)
            {
                return Redirect("/Events");
            }
        }

        if (User.IsInRole(AppRoles.Administrator) || User.IsInRole(AppRoles.Organization))
        {
            return Forbid();
        }

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var query = db
            .Events.AsNoTracking()
            .Where(e =>
                e.Status == EventStatus.Approved
                && e.Organization.Status != OrganizationStatus.Suspended
                && e.EndDateUtc >= nowUtc
            );

        if (!string.IsNullOrWhiteSpace(criteria.Search))
        {
            var search = criteria.Search.Trim();
            if (search.Length > MaxSearchLength)
            {
                search = search[..MaxSearchLength];
            }

            criteria.Search = search;

            // SQL LIKE with escaped wildcards is case-insensitive on both SQL Server (CI collation) and SQLite (ASCII).
            var pattern = $"%{EscapeLikePattern(search)}%";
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
            if (Enum.IsDefined(category))
            {
                query = query.Where(e => e.Category == category);
            }
            else
            {
                criteria.Category = null;
            }
        }

        if (criteria.EventType is { } eventType)
        {
            if (Enum.IsDefined(eventType))
            {
                query = query.Where(e => e.EventType == eventType);
            }
            else
            {
                criteria.EventType = null;
            }
        }

        if (criteria.DateFrom is { } from)
        {
            var fromUtc = ToUtcStartOfDay(from);
            query = query.Where(e => e.EndDateUtc >= fromUtc);
        }

        if (criteria.DateTo is { } to)
        {
            var startOfToUtc = ToUtcStartOfDay(to);
            var beforeUtc = startOfToUtc <= DateTime.MaxValue.AddDays(-1) ? startOfToUtc.AddDays(1) : DateTime.MaxValue;
            query = query.Where(e => e.StartDateUtc < beforeUtc);
        }

        string? dateRangeError = null;
        int totalCount;
        int totalPages;
        int page;
        List<EventCardViewModel> events;

        if (criteria.DateFrom is { } fromDate && criteria.DateTo is { } toDate && fromDate > toDate)
        {
            dateRangeError = "To date must be on or after the From date.";
            totalCount = 0;
            totalPages = 1;
            page = 1;
            events = [];
        }
        else
        {
            totalCount = await query.CountAsync(cancellationToken);
            totalPages = Math.Max(1, (int)Math.Ceiling(totalCount / (double)PageSize));
            page = Math.Clamp(criteria.Page, 1, totalPages);

            if (totalCount == 0)
            {
                events = [];
            }
            else
            {
                var rawEvents = await query
                    .OrderBy(e => e.StartDateUtc)
                    .ThenBy(e => e.EventId)
                    .Skip((page - 1) * PageSize)
                    .Take(PageSize)
                    .Select(e => new
                    {
                        e.EventId,
                        e.Title,
                        OrganizationId = e.Organization.Status == OrganizationStatus.Verified ? e.OrganizationId : 0,
                        OrganizationName = e.Organization.Name,
                        OrganizationShortCode = e.Organization.ShortCode,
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
                            e.OrganizationName,
                            e.OrganizationShortCode,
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
                            EventCapacityCalculator.IsRegistrationOpen(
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
                            OrganizationId = e.OrganizationId,
                        };
                    })
                    .ToList();
            }
        }

        var organizations = await cache.GetOrCreateAsync(CacheKeys.VerifiedOrganizations, async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5);
            return await db
                .Organizations.AsNoTracking()
                .Where(o => o.Status == OrganizationStatus.Verified)
                .OrderBy(o => o.Name)
                .Select(o => new OrganizationOption(o.OrganizationId, o.Name, o.ShortCode))
                .ToListAsync(cancellationToken);
        });

        return View(
            new EventListViewModel
            {
                Events = events,
                Criteria = criteria,
                Organizations = organizations ?? [],
                TotalCount = totalCount,
                Page = page,
                TotalPages = totalPages,
                DateRangeError = dateRangeError,
            }
        );
    }

    [HttpGet("Events/Details/{id:int}")]
    [OutputCache(PolicyName = "PublicAnonymous")]
    public async Task<IActionResult> Details(int id, CancellationToken cancellationToken)
    {
        if (User.IsInRole(AppRoles.Administrator) || User.IsInRole(AppRoles.Organization))
        {
            return Forbid();
        }

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var userId = 0;
        var hasStudentUserId =
            User.IsInRole(AppRoles.Student)
            && int.TryParse(
                User.FindFirstValue(ClaimTypes.NameIdentifier),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out userId
            );
        var studentId = hasStudentUserId ? userId : -1;

        var row = await db
            .Events.AsNoTracking()
            .Where(e =>
                e.EventId == id
                && e.Status == EventStatus.Approved
                && e.Organization.Status != OrganizationStatus.Suspended
            )
            .Select(e => new
            {
                e.EventId,
                OrganizationId = e.Organization.Status == OrganizationStatus.Verified ? e.OrganizationId : 0,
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
                e.PosterPath,
                e.Capacity,
                e.Status,
                Confirmed = e.Registrations.Count(r => r.Status == RegistrationStatus.Confirmed),
                RegistrationId = hasStudentUserId
                    ? e
                        .Registrations.Where(r => r.UserId == studentId && r.Status == RegistrationStatus.Confirmed)
                        .Select(r => (int?)r.RegistrationId)
                        .FirstOrDefault()
                    : null,
                RegistrationAttendanceStatus = hasStudentUserId
                    ? e
                        .Registrations.Where(r => r.UserId == studentId && r.Status == RegistrationStatus.Confirmed)
                        .Select(r => (AttendanceStatus?)r.AttendanceStatus)
                        .FirstOrDefault()
                    : null,
                IsBookmarked = hasStudentUserId && e.Bookmarks.Any(b => b.UserId == studentId),
            })
            .SingleOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return NotFound();
        }

        var isRegistered = row.RegistrationId.HasValue;
        var canCancelRegistration =
            isRegistered && row.RegistrationAttendanceStatus != AttendanceStatus.Present && row.EndDateUtc > nowUtc;

        return View(
            new EventDetailViewModel
            {
                EventId = row.EventId,
                OrganizationId = row.OrganizationId,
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
                PosterPath = row.PosterPath,
                Capacity = row.Capacity,
                ConfirmedRegistrations = row.Confirmed,
                IsRegistered = isRegistered,
                CurrentRegistrationId = row.RegistrationId,
                CurrentRegistrationAttendanceStatus = row.RegistrationAttendanceStatus,
                CanCancelRegistration = canCancelRegistration,
                IsBookmarked = row.IsBookmarked,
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
