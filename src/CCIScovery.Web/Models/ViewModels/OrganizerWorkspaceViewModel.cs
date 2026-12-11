using CCIScovery.Web.Models.Enums;

namespace CCIScovery.Web.Models.ViewModels;

public sealed record OrganizerEventRowViewModel(
    int EventId,
    string Title,
    EventStatus Status,
    DateTime StartDateUtc,
    int Capacity,
    int ConfirmedRegistrations
);

public sealed record OrganizerWorkspaceViewModel(
    string FullName,
    string? OrganizationName,
    OrganizationStatus? OrganizationStatus = null,
    IReadOnlyList<OrganizerEventRowViewModel>? Events = null,
    int Page = 1,
    int TotalPages = 1
)
{
    public IReadOnlyList<OrganizerEventRowViewModel> Events { get; init; } = Events ?? [];
}
