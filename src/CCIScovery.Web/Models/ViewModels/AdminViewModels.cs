using CCIScovery.Web.Models.Enums;

namespace CCIScovery.Web.Models.ViewModels;

public sealed record PendingEventModerationItemViewModel(
    int EventId,
    string Title,
    string OrganizationName,
    string OrganizationShortCode,
    EventCategory Category,
    DateTime StartDateUtc,
    DateTime EndDateUtc,
    int Capacity,
    string Venue
);

public sealed class AdminPendingEventsViewModel
{
    public required IReadOnlyList<PendingEventModerationItemViewModel> Events { get; init; }
}
