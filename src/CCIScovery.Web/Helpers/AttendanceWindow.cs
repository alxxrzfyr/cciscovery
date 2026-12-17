namespace CCIScovery.Web.Helpers;

/// <summary>
/// Enforces the attendance check-in window: organizers may check in confirmed attendees
/// starting two hours before the event begins until the event ends.
/// </summary>
public static class AttendanceWindow
{
    public static readonly TimeSpan EarlyCheckInLeadTime = TimeSpan.FromHours(2);

    public static DateTime OpensAtUtc(DateTime startDateUtc) =>
        startDateUtc >= DateTime.MinValue + EarlyCheckInLeadTime
            ? startDateUtc - EarlyCheckInLeadTime
            : DateTime.MinValue;

    public static bool IsNotYetOpen(DateTime startDateUtc, DateTime nowUtc) => nowUtc < OpensAtUtc(startDateUtc);

    public static bool IsClosed(DateTime endDateUtc, DateTime nowUtc) => endDateUtc <= nowUtc;

    public static bool IsOpen(DateTime startDateUtc, DateTime endDateUtc, DateTime nowUtc) =>
        !IsNotYetOpen(startDateUtc, nowUtc) && !IsClosed(endDateUtc, nowUtc);
}
