using CCIScovery.Web.Models.Enums;

namespace CCIScovery.Web.Models.ViewModels;

public sealed record BookmarkedEventItemViewModel(
    int EventId,
    string Title,
    string OrganizationShortCode,
    EventCategory Category,
    DateTime StartDateUtc,
    DateTime EndDateUtc,
    string Venue,
    int Capacity,
    int ConfirmedRegistrations,
    DateTime SavedAtUtc,
    string? PosterPath = null,
    DateTime RegistrationDeadlineUtc = default
);

public sealed class MyBookmarksViewModel
{
    public required IReadOnlyList<BookmarkedEventItemViewModel> Bookmarks { get; init; }
}

public sealed record ScheduleItemViewModel(
    int EventId,
    string Title,
    string OrganizationShortCode,
    DateTime StartDateUtc,
    DateTime EndDateUtc,
    string Venue,
    bool IsRegistered,
    bool IsBookmarked,
    bool HasConflict,
    IReadOnlyList<string> ConflictingEventTitles,
    string? PosterPath = null
);

public sealed class PersonalScheduleViewModel
{
    public required IReadOnlyList<ScheduleItemViewModel> Items { get; init; }
}
