using CCIScovery.Web.Domain.Enums;
using CCIScovery.Web.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CCIScovery.Web.Features.Events;

/// <summary>Public discovery query: approved, upcoming events only, filtered and paged in SQL with seat counts in one round trip.</summary>
public sealed class ListEventsQuery(AppDbContext db, TimeProvider clock)
{
    public const int PageSize = 12;

    public async Task<EventListViewModel> ExecuteAsync(
        EventSearchCriteria criteria,
        CancellationToken cancellationToken = default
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

        return new EventListViewModel
        {
            Events = events,
            Criteria = criteria,
            Organizations = organizations,
            TotalCount = totalCount,
            Page = page,
            TotalPages = totalPages,
        };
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
            local >= DateTime.MinValue + Infrastructure.Time.PhilippineTime.Offset
                ? local - Infrastructure.Time.PhilippineTime.Offset
                : DateTime.MinValue;
        return DateTime.SpecifyKind(utc, DateTimeKind.Utc);
    }
}
