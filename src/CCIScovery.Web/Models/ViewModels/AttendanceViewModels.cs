using CCIScovery.Web.Models.Enums;

namespace CCIScovery.Web.Models.ViewModels;

public sealed class AttendanceTicketViewModel
{
    public required int RegistrationId { get; init; }
    public required int EventId { get; init; }
    public required string EventTitle { get; init; }
    public required string OrganizationShortCode { get; init; }
    public required DateTime StartDateUtc { get; init; }
    public required string Venue { get; init; }
    public required string CheckInToken { get; init; }
    public required AttendanceStatus AttendanceStatus { get; init; }
    public string? QrSvgOrDataUri { get; init; }

    /// <summary>False for online events: no QR code, no check-in code, and no scan page.</summary>
    public bool SupportsCheckIn { get; init; } = true;
}

public sealed class AttendanceScanViewModel
{
    public required int EventId { get; init; }
    public required string EventTitle { get; init; }
    public required int ConfirmedCount { get; init; }
    public required int PresentCount { get; init; }
    public DateTime StartDateUtc { get; init; }
    public DateTime CheckInOpensUtc { get; init; }
    public DateTime EndDateUtc { get; init; }
    public bool IsCheckInNotYetOpen { get; init; }
    public bool IsCheckInClosed { get; init; }
    public bool IsCheckInManuallyClosed { get; set; }
    public string? Token { get; set; }
}
