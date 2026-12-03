using CCIScovery.Web.Helpers;
using CCIScovery.Web.Models.ViewModels;

namespace CCIScovery.Tests.Unit;

public sealed class ScheduleConflictDetectorTests
{
    private static readonly DateTime Day = new(2026, 12, 3, 0, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(8, 10, false)]
    [InlineData(12, 14, false)]
    [InlineData(13, 15, false)]
    [InlineData(9, 11, true)]
    [InlineData(11, 13, true)]
    [InlineData(9, 13, true)]
    [InlineData(10, 12, true)]
    public void Conflict_requires_overlapping_time_on_both_sides(int startHour, int endHour, bool overlaps)
    {
        var first = Item(1, "First event", 10, 12);
        var second = Item(2, "Second event", startHour, endHour);

        var firstConflicts = ScheduleConflictDetector.FindConflictingEventTitles(first, [second]);
        var secondConflicts = ScheduleConflictDetector.FindConflictingEventTitles(second, [first]);

        Assert.Equal(overlaps ? [second.Title] : Array.Empty<string>(), firstConflicts);
        Assert.Equal(overlaps ? [first.Title] : Array.Empty<string>(), secondConflicts);
    }

    [Fact]
    public void Conflict_ignores_the_same_event_but_returns_titles_of_distinct_overlapping_events()
    {
        var item = Item(1, "First event", 10, 13);
        var second = Item(2, "Second event", 10, 11);
        var third = Item(3, "Third event", 11, 12);

        var conflicts = ScheduleConflictDetector.FindConflictingEventTitles(item, [item, second, third]);

        Assert.Equal([second.Title, third.Title], conflicts);
    }

    private static ScheduleItemViewModel Item(int id, string title, int startHour, int endHour) =>
        new(id, title, "AWSCC", Day.AddHours(startHour), Day.AddHours(endHour), "Lab", true, false, false, []);
}
