using CCIScovery.Web.Helpers;
using CCIScovery.Web.Models.ViewModels;

namespace CCIScovery.Tests.Unit;

[TestFixture]
public sealed class ScheduleConflictDetectorTests
{
    private static readonly DateTime Day = new(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc);

    [TestCase(8, 10, false)]
    [TestCase(12, 14, false)]
    [TestCase(13, 15, false)]
    [TestCase(9, 11, true)]
    [TestCase(11, 13, true)]
    [TestCase(9, 13, true)]
    [TestCase(10, 12, true)]
    public void Conflict_requires_overlapping_time_on_both_sides(int startHour, int endHour, bool overlaps)
    {
        // Arrange
        var first = Item(1, "First event", 10, 12);
        var second = Item(2, "Second event", startHour, endHour);

        // Act
        var firstConflicts = ScheduleConflictDetector.FindConflictingEventTitles(first, [second]);
        var secondConflicts = ScheduleConflictDetector.FindConflictingEventTitles(second, [first]);

        // Assert
        Assert.That(firstConflicts, Is.EqualTo(overlaps ? new[] { second.Title } : Array.Empty<string>()));
        Assert.That(secondConflicts, Is.EqualTo(overlaps ? new[] { first.Title } : Array.Empty<string>()));
    }

    [Test]
    public void Conflict_ignores_the_same_event_but_returns_titles_of_distinct_overlapping_events()
    {
        // Arrange
        var item = Item(1, "First event", 10, 13);
        var second = Item(2, "Second event", 10, 11);
        var third = Item(3, "Third event", 11, 12);

        // Act
        var conflicts = ScheduleConflictDetector.FindConflictingEventTitles(item, [item, second, third]);

        // Assert
        Assert.That(conflicts, Is.EqualTo(new[] { second.Title, third.Title }));
    }

    private static ScheduleItemViewModel Item(int id, string title, int startHour, int endHour) =>
        new(id, title, "AWSCC", Day.AddHours(startHour), Day.AddHours(endHour), "Lab", true, false, false, []);
}
