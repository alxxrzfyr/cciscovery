using CCIScovery.Web.Domain.Enums;

namespace CCIScovery.Web.Features.Events;

/// <summary>Pure seat and registration-window rules, kept free of EF so they are cheap to unit test.</summary>
public static class EventCapacityCalculator
{
    public static int RemainingSeats(int capacity, int confirmedRegistrations) =>
        Math.Max(0, capacity - Math.Max(0, confirmedRegistrations));

    public static bool IsRegistrationOpen(
        EventStatus status,
        DateTime registrationDeadlineUtc,
        int capacity,
        int confirmedRegistrations,
        DateTime nowUtc
    ) =>
        status == EventStatus.Approved
        && nowUtc <= registrationDeadlineUtc
        && RemainingSeats(capacity, confirmedRegistrations) > 0;
}
