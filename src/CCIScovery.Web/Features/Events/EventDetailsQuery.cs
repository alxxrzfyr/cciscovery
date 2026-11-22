using CCIScovery.Web.Domain.Enums;
using CCIScovery.Web.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace CCIScovery.Web.Features.Events;

public sealed class EventDetailsQuery(AppDbContext db, TimeProvider clock)
{
    /// <summary>Returns null for unknown ids and for events that are not Approved, so unreviewed events never leak.</summary>
    public async Task<EventDetailViewModel?> ExecuteAsync(int eventId, CancellationToken cancellationToken = default)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;

        var row = await db
            .Events.AsNoTracking()
            .Where(e => e.EventId == eventId && e.Status == EventStatus.Approved)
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
            return null;
        }

        return new EventDetailViewModel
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
            RegistrationOpen = EventCapacityCalculator.IsRegistrationOpen(
                row.Status,
                row.RegistrationDeadlineUtc,
                row.Capacity,
                row.Confirmed,
                nowUtc
            ),
        };
    }
}
