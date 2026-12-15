using CCIScovery.Web.Helpers;
using CCIScovery.Web.Models.Enums;

namespace CCIScovery.Tests.Unit;

[TestFixture]
public sealed class EventCapacityCalculatorTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Deadline = Now.AddDays(2);

    [TestCase(40, 0, 40)]
    [TestCase(40, 1, 39)]
    [TestCase(40, 40, 0)]
    [TestCase(40, 55, 0)]
    [TestCase(40, -3, 40)]
    public void RemainingSeats_is_capacity_minus_confirmed_and_never_negative(int capacity, int confirmed, int expected)
    {
        // Arrange & Act
        var remaining = EventCapacityCalculator.RemainingSeats(capacity, confirmed);

        // Assert
        Assert.That(remaining, Is.EqualTo(expected));
    }

    [Test]
    public void Registration_is_open_for_an_approved_event_with_seats_before_the_deadline()
    {
        // Arrange & Act
        var isOpen = EventCapacityCalculator.IsRegistrationOpen(EventStatus.Approved, Deadline, 10, 3, Now);

        // Assert
        Assert.That(isOpen, Is.True);
    }

    [Test]
    public void Registration_is_open_exactly_at_the_deadline()
    {
        // Arrange & Act
        var isOpen = EventCapacityCalculator.IsRegistrationOpen(EventStatus.Approved, Deadline, 10, 3, Deadline);

        // Assert
        Assert.That(isOpen, Is.True);
    }

    [Test]
    public void Registration_is_closed_after_the_deadline()
    {
        // Arrange & Act
        var isOpen = EventCapacityCalculator.IsRegistrationOpen(
            EventStatus.Approved,
            Deadline,
            10,
            3,
            Deadline.AddSeconds(1)
        );

        // Assert
        Assert.That(isOpen, Is.False);
    }

    [Test]
    public void Registration_is_closed_when_the_event_is_full()
    {
        // Arrange & Act
        var isOpen = EventCapacityCalculator.IsRegistrationOpen(EventStatus.Approved, Deadline, 10, 10, Now);

        // Assert
        Assert.That(isOpen, Is.False);
    }

    [TestCase(EventStatus.Draft)]
    [TestCase(EventStatus.PendingApproval)]
    [TestCase(EventStatus.Rejected)]
    [TestCase(EventStatus.Cancelled)]
    [TestCase(EventStatus.Completed)]
    public void Registration_is_closed_unless_the_event_is_approved(EventStatus status)
    {
        // Arrange & Act
        var isOpen = EventCapacityCalculator.IsRegistrationOpen(status, Deadline, 10, 0, Now);

        // Assert
        Assert.That(isOpen, Is.False);
    }
}
