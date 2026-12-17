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
    string Venue,
    string Description = "",
    EventType EventType = EventType.OnSite,
    DateTime? RegistrationDeadlineUtc = null,
    string? VenueMapUrl = null
);

public sealed class AdminPendingEventsViewModel
{
    public required IReadOnlyList<PendingEventModerationItemViewModel> Events { get; init; }
    public int Page { get; init; } = 1;
    public int TotalPages { get; init; } = 1;
}

public sealed record AdminOrganizationItemViewModel(
    int OrganizationId,
    string Name,
    string ShortCode,
    string? ContactEmail,
    OrganizationStatus Status,
    int EventCount,
    DateTime CreatedAtUtc,
    string Description = ""
);

public sealed class AdminOrganizationsViewModel
{
    public required IReadOnlyList<AdminOrganizationItemViewModel> Organizations { get; init; }
    public int Page { get; init; } = 1;
    public int TotalPages { get; init; } = 1;
}

public sealed record AdminUserItemViewModel(
    int UserId,
    string FullName,
    string Email,
    string Role,
    int? OrganizationId,
    string? OrganizationName
);

public sealed class AdminUsersViewModel
{
    public required IReadOnlyList<AdminUserItemViewModel> Users { get; init; }
    public required IReadOnlyList<OrganizationOption> Organizations { get; init; }
    public int Page { get; init; } = 1;
    public int TotalPages { get; init; } = 1;
}

public static class ApprovedEventScopes
{
    public const string All = "all";
    public const string Upcoming = "upcoming";
    public const string Past = "past";

    public static string Normalize(string? scope) =>
        scope?.Trim().ToLowerInvariant() switch
        {
            Upcoming => Upcoming,
            Past => Past,
            _ => All,
        };
}

public sealed record ApprovedEventItemViewModel(
    int EventId,
    string Title,
    string OrganizationName,
    string OrganizationShortCode,
    EventCategory Category,
    DateTime StartDateUtc,
    DateTime EndDateUtc,
    string Venue,
    int Capacity,
    int ConfirmedRegistrations,
    bool IsPast
);

public sealed class AdminApprovedEventsViewModel
{
    public required IReadOnlyList<ApprovedEventItemViewModel> Events { get; init; }
    public string Scope { get; init; } = ApprovedEventScopes.All;
    public int AllCount { get; init; }
    public int UpcomingCount { get; init; }
    public int PastCount { get; init; }
    public int Page { get; init; } = 1;
    public int TotalPages { get; init; } = 1;
}

public sealed class AdminEventDetailsViewModel
{
    public required int EventId { get; init; }
    public required string Title { get; init; }
    public required string Description { get; init; }
    public required string OrganizationName { get; init; }
    public required string OrganizationShortCode { get; init; }
    public required OrganizationStatus OrganizationStatus { get; init; }
    public required EventCategory Category { get; init; }
    public required EventType EventType { get; init; }
    public required EventStatus Status { get; init; }
    public required DateTime StartDateUtc { get; init; }
    public required DateTime EndDateUtc { get; init; }
    public required DateTime RegistrationDeadlineUtc { get; init; }
    public required string Venue { get; init; }
    public string? VenueMapUrl { get; init; }
    public string? PosterPath { get; init; }
    public required int Capacity { get; init; }
    public required int ConfirmedRegistrations { get; init; }
    public required int PresentRegistrations { get; init; }
    public required DateTime CreatedAtUtc { get; init; }
    public DateTime? UpdatedAtUtc { get; init; }
    public string? ReturnReason { get; init; }
    public string? ReturnScope { get; init; }
}
