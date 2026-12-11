using CCIScovery.Web.Models.ViewModels;

namespace CCIScovery.Web.Helpers;

public static class ScheduleConflictDetector
{
    public static IReadOnlyList<string> FindConflictingEventTitles(
        ScheduleItemViewModel item,
        IEnumerable<ScheduleItemViewModel> schedule
    )
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(schedule);

        return schedule
            .Where(other =>
                other.EventId != item.EventId
                && item.StartDateUtc < other.EndDateUtc
                && other.StartDateUtc < item.EndDateUtc
            )
            .Select(other => other.Title)
            .ToArray();
    }
}
