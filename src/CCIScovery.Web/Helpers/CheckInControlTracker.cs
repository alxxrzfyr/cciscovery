using System.Collections.Concurrent;

namespace CCIScovery.Web.Helpers;

/// <summary>
/// Tracks organizer manual check-in close/reopen toggles per event for the lifetime of the running app.
/// The locked 5-table schema has no check-in override column, so this state is intentionally in-memory.
/// </summary>
public sealed class CheckInControlTracker
{
    private readonly ConcurrentDictionary<int, byte> _manuallyClosed = new();

    public bool IsManuallyClosed(int eventId) => _manuallyClosed.ContainsKey(eventId);

    public void Close(int eventId) => _manuallyClosed[eventId] = 0;

    public void Reopen(int eventId) => _manuallyClosed.TryRemove(eventId, out _);
}
