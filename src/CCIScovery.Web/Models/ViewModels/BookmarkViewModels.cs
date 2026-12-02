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
    DateTime SavedAtUtc
);

public sealed class MyBookmarksViewModel
{
    public required IReadOnlyList<BookmarkedEventItemViewModel> Bookmarks { get; init; }
}
