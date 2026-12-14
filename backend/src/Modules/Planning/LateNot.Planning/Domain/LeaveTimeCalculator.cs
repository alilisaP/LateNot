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
    /// <param name="notBefore">
    /// The earliest the user can set off (e.g. when the previous event ends). The leave time is never earlier than this;
    /// whether the itinerary is still possible is decided by <see cref="Rank"/>.
    /// </param>
    public static LeavePlan Calculate(Itinerary itinerary, Duration buffer, Instant arriveBy, Instant? notBefore = null)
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
            LeaveAt: Max(firstDeparture - walkToStop - buffer, notBefore),
            FirstDeparture: firstDeparture,
            WalkToStop: walkToStop,
            Buffer: buffer,
            Slack: arriveBy - itinerary.End);
    }

    /// <summary>
    /// How much earlier than the very latest possible leave time we are willing to leave to get a simpler or safer trip.
    /// </summary>
    public static readonly Duration DefaultTolerance = Duration.FromMinutes(5);

    /// <summary>
    /// A walk-only journey that takes much longer than the fastest ride is no real choice (the planner offers it as a
    /// fallback): it is dropped. A short walk stays, and so does a walk when there is nothing else.
    /// </summary>
    public static readonly double PointlessWalkFactor = 1.5;

    private static IReadOnlyList<Itinerary> WithoutPointlessWalks(IReadOnlyList<Itinerary> itineraries)
    {
        var rides = itineraries.Where(i => i.Legs.Any(l => l.IsTransit)).ToList();
        if (rides.Count == 0) return itineraries;

        var fastestRide = rides.Min(i => i.End - i.Start);
        return itineraries
            .Where(i => i.Legs.Any(l => l.IsTransit) || i.End - i.Start <= fastestRide * PointlessWalkFactor)
            .ToList();
    }

    /// <summary>
    /// The same rides at different times (tram 17 at 07:37 and again at 07:46) are one route, not two choices: only the one
    /// that leaves latest and still arrives in time is kept. Different lines, or the same lines in another order, stay apart.
    /// </summary>
    private static List<LeavePlan> OneTripPerRoute(List<LeavePlan> plans) => plans
        .GroupBy(p => RouteKey(p.Itinerary))
        .Select(g => g.OrderByDescending(p => p.LeaveAt).First())
        .ToList();

    private static string RouteKey(Itinerary itinerary) =>
        string.Join('>', itinerary.Legs.Where(l => l.IsTransit).Select(l => $"{l.Mode}:{l.RouteShortName}"));

    private static Instant Max(Instant value, Instant? floor) => floor is { } f && f > value ? f : value;

    /// <summary>The recommended itinerary, or null when none arrives in time. See <see cref="Rank"/>.</summary>
    public static LeavePlan? Choose(IEnumerable<Itinerary> itineraries, Duration buffer, Instant arriveBy, Duration? tolerance = null, Instant? notBefore = null) =>
        Rank(itineraries, buffer, arriveBy, tolerance, notBefore).FirstOrDefault();

    /// <summary>
    /// When nothing arrives in time (e.g. every option is late after real-time delays): the plan that still gets there soonest,
    /// among those that can be started at all (see <paramref name="notBefore"/>). Null when there is none.
    /// </summary>
    public static LeavePlan? EarliestArrival(IEnumerable<Itinerary> itineraries, Duration buffer, Instant arriveBy, Instant? notBefore = null) =>
        itineraries
            .Select(i => Calculate(i, buffer, arriveBy, notBefore))
            .Where(p => notBefore is not { } floor || p.FirstDeparture - p.WalkToStop >= floor)
            .OrderBy(p => p.Itinerary.End)
            .ThenBy(p => p.Itinerary.Transfers)
            .FirstOrDefault();

    /// <summary>
    /// Every itinerary that arrives by <paramref name="arriveBy"/>, best first.
    /// The recommendation is chosen among the trips whose leave time is within <paramref name="tolerance"/> of the
    /// latest one: fewest transfers, then most slack (a safer arrival), then least walking. Leaving a few minutes
    /// earlier is a fair price for a direct trip or a margin, while a trip that is much earlier is never preferred.
    /// The remaining options follow by latest leave time. Late arrivals are excluded (e.g. after a real-time delay).
    /// With <paramref name="notBefore"/>, itineraries whose walk to the first stop would have to start before it are
    /// excluded too: you cannot set off before the previous event ends. The buffer may eat into that time, the walk may not.
    /// </summary>
    public static IReadOnlyList<LeavePlan> Rank(
        IEnumerable<Itinerary> itineraries, Duration buffer, Instant arriveBy, Duration? tolerance = null, Instant? notBefore = null)
    {
        var plans = WithoutPointlessWalks(itineraries.ToList())
            .Where(i => i.End <= arriveBy)
            .Select(i => Calculate(i, buffer, arriveBy, notBefore))
            .Where(p => notBefore is not { } floor || p.FirstDeparture - p.WalkToStop >= floor)
            .ToList();
        plans = OneTripPerRoute(plans);
        if (plans.Count == 0) return [];

        var latest = plans.Max(p => p.LeaveAt);
        var window = tolerance ?? DefaultTolerance;
        var recommended = plans
            .Where(p => p.LeaveAt >= latest - window)
            .OrderBy(p => p.Itinerary.Transfers)
            .ThenByDescending(p => p.Slack)
            .ThenBy(p => p.Itinerary.WalkTime)
            .First();

        var others = plans
            .Where(p => !ReferenceEquals(p, recommended))
            .OrderByDescending(p => p.LeaveAt)
            .ThenBy(p => p.Itinerary.Transfers)
            .ThenBy(p => p.Itinerary.WalkTime);

        return [recommended, .. others];
    }
}
