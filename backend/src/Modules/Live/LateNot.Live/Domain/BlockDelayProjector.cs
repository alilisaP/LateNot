using NodaTime;

namespace LateNot.Live.Domain;

/// <summary>
/// A trip that has not started has no vehicle under its own id, but the vehicle that will run it is known: it is running an
/// earlier trip of the same block right now. If that vehicle is late, the next trip starts late too, except that the
/// layover at the terminus gives it a chance to catch up (and an early vehicle just waits there for its time).
/// So the expected delay of a later trip is the vehicle's delay now, minus the scheduled layover of every trip change on the way,
/// never below zero.
/// </summary>
public static class BlockDelayProjector
{
    /// <summary>Further ahead than this, how late a vehicle is now says little about how late it will be.</summary>
    public static readonly Duration DefaultHorizon = Duration.FromHours(2);

    /// <param name="block">The vehicle's trips for the day, in order.</param>
    /// <param name="currentIndex">The trip the vehicle is running now.</param>
    /// <param name="targetIndex">The later trip we want the delay of.</param>
    /// <param name="currentDelay">The vehicle's delay on its current trip (negative = early).</param>
    /// <param name="reportedAt">When that delay was observed; the target must depart within <paramref name="horizon"/> of it.</param>
    /// <returns>The expected delay at the start of the target trip, or null when the target is not after the current trip or too far ahead.</returns>
    public static Duration? Project(
        IReadOnlyList<ScheduledTrip> block, int currentIndex, int targetIndex, Duration currentDelay, Instant reportedAt, Duration? horizon = null)
    {
        if (currentIndex < 0 || targetIndex <= currentIndex || targetIndex >= block.Count) return null;
        if (block[targetIndex].FirstDeparture - reportedAt > (horizon ?? DefaultHorizon)) return null;

        // An early vehicle waits for its departure time, so it never starts a trip before schedule.
        var delay = currentDelay > Duration.Zero ? currentDelay : Duration.Zero;
        for (var k = currentIndex; k < targetIndex; k++)
        {
            var layover = block[k + 1].FirstDeparture - block[k].LastArrival;
            if (layover > Duration.Zero) delay = delay > layover ? delay - layover : Duration.Zero;
        }
        return delay;
    }
}
