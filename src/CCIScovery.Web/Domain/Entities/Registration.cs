using CCIScovery.Web.Domain.Enums;

namespace CCIScovery.Web.Domain.Entities;

public sealed class Registration
{
    public int RegistrationId { get; set; }

    public int UserId { get; set; }
    public ApplicationUser User { get; set; } = null!;

    public int EventId { get; set; }
    public Event Event { get; set; } = null!;

    public DateTime RegisteredAtUtc { get; set; } = DateTime.UtcNow;
    public RegistrationStatus Status { get; set; } = RegistrationStatus.Confirmed;
    public AttendanceStatus AttendanceStatus { get; set; } = AttendanceStatus.Pending;
    public DateTime? CheckedInAtUtc { get; set; }

    /// <summary>Opaque, unique value encoded into the attendance QR code for this registration.</summary>
    public string CheckInToken { get; set; } = string.Empty;
}
