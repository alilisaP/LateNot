using System.Collections.Concurrent;
using LateNot.Planning.Contracts;
using NodaTime;

namespace LateNot.Notifications.Features.Reminders;

/// <summary>
/// Remembers planned leave times (per occurrence) for a few minutes so a 30-second tick does not hit the journey planner every time.
/// A null result ("no origin" or "nothing arrives in time") is cached too. Failures are not cached.
/// </summary>
internal sealed class LeaveInfoCache(Duration ttl)
{
    private readonly ConcurrentDictionary<(Guid EventId, Instant OccurrenceStart), (LeaveInfo? Info, Instant At)> _entries = new();

    public bool TryGet(Guid eventId, Instant occurrenceStart, Instant now, out LeaveInfo? info)
    {
        if (_entries.TryGetValue((eventId, occurrenceStart), out var entry) && now - entry.At < ttl)
        {
            info = entry.Info;
            return true;
        }

        info = null;
        return false;
    }

    public void Set(Guid eventId, Instant occurrenceStart, LeaveInfo? info, Instant now) => _entries[(eventId, occurrenceStart)] = (info, now);
}
