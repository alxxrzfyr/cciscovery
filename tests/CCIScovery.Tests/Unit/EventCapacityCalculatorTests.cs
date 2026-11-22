using CCIScovery.Web.Domain.Enums;
using CCIScovery.Web.Features.Events;

namespace CCIScovery.Tests.Unit;

public sealed class EventCapacityCalculatorTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Deadline = Now.AddDays(2);

    [Theory]
    [InlineData(40, 0, 40)]
    [InlineData(40, 1, 39)]
    [InlineData(40, 40, 0)]
    [InlineData(40, 55, 0)]
    [InlineData(40, -3, 40)]
    public void RemainingSeats_is_capacity_minus_confirmed_and_never_negative(
        int capacity,
        int confirmed,
        int expected
    ) => Assert.Equal(expected, EventCapacityCalculator.RemainingSeats(capacity, confirmed));

    [Fact]
    public void Registration_is_open_for_an_approved_event_with_seats_before_the_deadline() =>
        Assert.True(EventCapacityCalculator.IsRegistrationOpen(EventStatus.Approved, Deadline, 10, 3, Now));

    [Fact]
    public void Registration_is_open_exactly_at_the_deadline() =>
        Assert.True(EventCapacityCalculator.IsRegistrationOpen(EventStatus.Approved, Deadline, 10, 3, Deadline));

    [Fact]
    public void Registration_is_closed_after_the_deadline() =>
        Assert.False(
            EventCapacityCalculator.IsRegistrationOpen(EventStatus.Approved, Deadline, 10, 3, Deadline.AddSeconds(1))
        );

    [Fact]
    public void Registration_is_closed_when_the_event_is_full() =>
        Assert.False(EventCapacityCalculator.IsRegistrationOpen(EventStatus.Approved, Deadline, 10, 10, Now));

    [Theory]
    [InlineData(EventStatus.Draft)]
    [InlineData(EventStatus.PendingApproval)]
    [InlineData(EventStatus.Rejected)]
    [InlineData(EventStatus.Cancelled)]
    [InlineData(EventStatus.Completed)]
    public void Registration_is_closed_unless_the_event_is_approved(EventStatus status) =>
        Assert.False(EventCapacityCalculator.IsRegistrationOpen(status, Deadline, 10, 0, Now));
}
