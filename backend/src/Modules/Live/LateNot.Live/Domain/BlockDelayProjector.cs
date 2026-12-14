using NodaTime;

namespace LateNot.Live.Domain;

/// <summary>
/// Expected delay of a trip that has not started: the delay of the vehicle on an earlier trip of its block, less the
/// scheduled layover at each trip change, never below zero.
/// </summary>
public static class BlockDelayProjector
{
    /// <summary>Further ahead than this the current delay says little.</summary>
    public static readonly Duration DefaultHorizon = Duration.FromHours(2);

    /// <returns>Null when the target is not after the current trip or too far ahead.</returns>
    public static Duration? Project(
        IReadOnlyList<ScheduledTrip> block, int currentIndex, int targetIndex, Duration currentDelay, Instant reportedAt, Duration? horizon = null)
    {
        if (currentIndex < 0 || targetIndex <= currentIndex || targetIndex >= block.Count) return null;
        if (block[targetIndex].FirstDeparture - reportedAt > (horizon ?? DefaultHorizon)) return null;

        // An early vehicle waits for its departure time.
        var delay = currentDelay > Duration.Zero ? currentDelay : Duration.Zero;
        for (var k = currentIndex; k < targetIndex; k++)
        {
            var layover = block[k + 1].FirstDeparture - block[k].LastArrival;
            if (layover > Duration.Zero) delay = delay > layover ? delay - layover : Duration.Zero;
        }
        return delay;
    }
}
