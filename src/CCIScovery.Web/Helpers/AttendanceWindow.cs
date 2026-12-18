using CCIScovery.Web.Models.Enums;

namespace CCIScovery.Web.Helpers;

/// <summary>
/// Enforces the attendance check-in window: organizers may check in confirmed attendees
/// starting two hours before the event begins until the event ends plus a short grace period.
/// Camera check-in is only offered for events with an on-site component (on-site or hybrid).
/// </summary>
public static class AttendanceWindow
{
    public static readonly TimeSpan EarlyCheckInLeadTime = TimeSpan.FromHours(2);

    /// <summary>Keeps check-in open briefly after the scheduled end so it does not close instantly.</summary>
    public static readonly TimeSpan PostEndGracePeriod = TimeSpan.FromMinutes(5);

    /// <summary>Online events have no physical check-in, so no QR ticket, code, or scan page.</summary>
    public static bool SupportsCheckIn(EventType eventType) => eventType != EventType.Online;

    public static DateTime OpensAtUtc(DateTime startDateUtc) =>
        startDateUtc >= DateTime.MinValue + EarlyCheckInLeadTime
            ? startDateUtc - EarlyCheckInLeadTime
            : DateTime.MinValue;

    public static bool IsNotYetOpen(DateTime startDateUtc, DateTime nowUtc) => nowUtc < OpensAtUtc(startDateUtc);

    public static bool IsClosed(DateTime endDateUtc, DateTime nowUtc)
    {
        var closesAtUtc =
            endDateUtc <= DateTime.MaxValue - PostEndGracePeriod ? endDateUtc + PostEndGracePeriod : DateTime.MaxValue;
        return nowUtc >= closesAtUtc;
    }

    public static bool IsOpen(DateTime startDateUtc, DateTime endDateUtc, DateTime nowUtc) =>
        !IsNotYetOpen(startDateUtc, nowUtc) && !IsClosed(endDateUtc, nowUtc);
}
