using System.ComponentModel.DataAnnotations;
using CCIScovery.Web.Helpers;
using CCIScovery.Web.Models.Enums;

namespace CCIScovery.Web.Models.ViewModels;

public sealed class EventSearchCriteria
{
    [StringLength(100)]
    public string? Search { get; set; }
    public int? OrganizationId { get; set; }
    public EventCategory? Category { get; set; }
    public EventType? EventType { get; set; }
    public DateOnly? DateFrom { get; set; }
    public DateOnly? DateTo { get; set; }

    public int Page
    {
        get;
        set => field = Math.Max(1, value);
    } = 1;
}

public sealed record OrganizationOption(
    int OrganizationId,
    string Name,
    string ShortCode,
    OrganizationStatus? Status = null
);

public sealed record EventCardViewModel(
    int EventId,
    string Title,
    string OrganizationName,
    string OrganizationShortCode,
    EventCategory Category,
    EventType EventType,
    DateTime StartDateUtc,
    DateTime EndDateUtc,
    string Venue,
    int Capacity,
    int ConfirmedRegistrations,
    DateTime RegistrationDeadlineUtc = default,
    bool IsRegistered = false,
    int? CurrentRegistrationId = null,
    bool IsBookmarked = false,
    bool RegistrationOpen = true,
    string? PosterPath = null,
    string? Description = null
)
{
    public int OrganizationId { get; init; }
    public int RemainingSeats => EventCapacityCalculator.RemainingSeats(Capacity, ConfirmedRegistrations);
}

public sealed class EventListViewModel
{
    public required IReadOnlyList<EventCardViewModel> Events { get; init; }
    public required EventSearchCriteria Criteria { get; init; }
    public required IReadOnlyList<OrganizationOption> Organizations { get; init; }
    public required int TotalCount { get; init; }
    public required int Page { get; init; }
    public required int TotalPages { get; init; }
    public string? DateRangeError { get; init; }
}

public sealed class EventDetailViewModel
{
    public required int EventId { get; init; }
    public int OrganizationId { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required string OrganizationName { get; init; }
    public required string OrganizationShortCode { get; init; }
    public required EventCategory Category { get; init; }
    public required EventType EventType { get; init; }
    public required DateTime StartDateUtc { get; init; }
    public required DateTime EndDateUtc { get; init; }
    public required DateTime RegistrationDeadlineUtc { get; init; }
    public required string Venue { get; init; }
    public string? VenueMapUrl { get; init; }
    public string? PosterPath { get; init; }
    public required int Capacity { get; init; }
    public required int ConfirmedRegistrations { get; init; }
    public required bool RegistrationOpen { get; init; }
    public bool IsRegistered { get; init; }
    public int? CurrentRegistrationId { get; init; }
    public AttendanceStatus? CurrentRegistrationAttendanceStatus { get; init; }
    public bool CanCancelRegistration { get; init; }
    public bool IsBookmarked { get; init; }

    public int RemainingSeats => EventCapacityCalculator.RemainingSeats(Capacity, ConfirmedRegistrations);
}
