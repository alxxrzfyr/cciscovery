using CCIScovery.Web.Models.Enums;

namespace CCIScovery.Web.Models.ViewModels;

public sealed record StudentRegistrationItemViewModel(
    int RegistrationId,
    int EventId,
    string EventTitle,
    string OrganizationShortCode,
    DateTime StartDateUtc,
    DateTime EndDateUtc,
    string Venue,
    RegistrationStatus Status,
    AttendanceStatus AttendanceStatus,
    string? PosterPath = null
);

public sealed class MyRegistrationsViewModel
{
    public required IReadOnlyList<StudentRegistrationItemViewModel> Registrations { get; init; }
}
