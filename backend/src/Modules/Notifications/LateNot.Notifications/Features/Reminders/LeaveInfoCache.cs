using System.Collections.Concurrent;
using LateNot.Planning.Contracts;
using NodaTime;

namespace LateNot.Notifications.Features.Reminders;

/// <summary>
/// Remembers planned leave times (per occurrence) so a 30-second tick does not hit the journey planner every time.
/// Far from the leave time a plan is kept for <c>ttl</c> (minutes); once leaving is near it is kept only for <c>nearTtl</c>
/// (seconds), because that is when live delays change the plan and the user needs to hear about it quickly.
/// "No plan" results are cached too. Failures are not cached.
/// </summary>
internal sealed class LeaveInfoCache(Duration ttl, Duration? nearTtl = null, Duration? nearWindow = null)
{
    private readonly Duration _nearTtl = nearTtl ?? ttl;
    private readonly Duration _nearWindow = nearWindow ?? Duration.FromMinutes(75);
    private readonly ConcurrentDictionary<(Guid EventId, Instant OccurrenceStart), (PlanStatus Status, Instant At)> _entries = new();

    public bool TryGet(Guid eventId, Instant occurrenceStart, Instant now, out PlanStatus status)
    {
        if (_entries.TryGetValue((eventId, occurrenceStart), out var entry))
        {
            var leaveAt = (entry.Status.OnTime ?? entry.Status.Late)?.LeaveAt;
            var limit = leaveAt is { } at && at - now <= _nearWindow ? _nearTtl : ttl;
            if (now - entry.At < limit)
            {
                status = entry.Status;
                return true;
            }
        }

        status = PlanStatus.Nothing;
        return false;
    }

    public void Set(Guid eventId, Instant occurrenceStart, PlanStatus status, Instant now) => _entries[(eventId, occurrenceStart)] = (status, now);
}
