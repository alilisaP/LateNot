using NodaTime;

namespace LateNot.Planning.Domain;

/// <summary>
/// When to leave for an <see cref="Itinerary"/>.
/// <see cref="LeaveAt"/> = first transit departure − walk to that stop − personal buffer.
/// </summary>
/// <param name="FirstDeparture">Expected departure of the first transit leg; for walk-only itineraries, when walking starts.</param>
/// <param name="WalkToStop">Time spent walking before the first transit departure.</param>
/// <param name="Slack">How much earlier than the deadline the itinerary arrives.</param>
public sealed record LeavePlan(
    Itinerary Itinerary,
    Instant LeaveAt,
    Instant FirstDeparture,
    Duration WalkToStop,
    Duration Buffer,
    Duration Slack);

public static class LeaveTimeCalculator
{
    /// <summary>Leave time for one itinerary. Throws if the buffer is negative.</summary>
    public static LeavePlan Calculate(Itinerary itinerary, Duration buffer, Instant arriveBy)
    {
        if (buffer < Duration.Zero)
            throw new ArgumentOutOfRangeException(nameof(buffer), "Buffer must not be negative.");

        var firstTransit = itinerary.Legs.FirstOrDefault(l => l.IsTransit);

        Instant firstDeparture;
        Duration walkToStop;
        if (firstTransit is null)
        {
            // Walk-only: no stop to catch, so the walk itself is the trip.
            firstDeparture = itinerary.Start;
            walkToStop = Duration.Zero;
        }
        else
        {
            firstDeparture = firstTransit.Start;
            walkToStop = itinerary.Legs
                .TakeWhile(l => !l.IsTransit)
                .Aggregate(Duration.Zero, (sum, l) => sum + (l.End - l.Start));
        }

        return new LeavePlan(
            itinerary,
            LeaveAt: firstDeparture - walkToStop - buffer,
            FirstDeparture: firstDeparture,
            WalkToStop: walkToStop,
            Buffer: buffer,
            Slack: arriveBy - itinerary.End);
    }

    /// <summary>
    /// Picks the best itinerary that still arrives by <paramref name="arriveBy"/>: the latest leave time
    /// (least time spent travelling), then fewer transfers, then less walking.
    /// Returns null when no itinerary makes it, e.g. because a real-time delay pushed all of them past the deadline.
    /// </summary>
    public static LeavePlan? Choose(IEnumerable<Itinerary> itineraries, Duration buffer, Instant arriveBy) =>
        itineraries
            .Where(i => i.End <= arriveBy)
            .Select(i => Calculate(i, buffer, arriveBy))
            .OrderByDescending(p => p.LeaveAt)
            .ThenBy(p => p.Itinerary.Transfers)
            .ThenBy(p => p.Itinerary.WalkTime)
            .FirstOrDefault();
}
