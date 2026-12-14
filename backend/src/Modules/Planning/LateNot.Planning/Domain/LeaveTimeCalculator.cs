using NodaTime;

namespace LateNot.Planning.Domain;

/// <summary>When to leave: first transit departure − walk to that stop − buffer.</summary>
public sealed record LeavePlan(
    Itinerary Itinerary,
    Instant LeaveAt,
    Instant FirstDeparture,
    Duration WalkToStop,
    Duration Buffer,
    Duration Slack);

public static class LeaveTimeCalculator
{
    public static LeavePlan Calculate(Itinerary itinerary, Duration buffer, Instant arriveBy, Instant? notBefore = null)
    {
        if (buffer < Duration.Zero)
            throw new ArgumentOutOfRangeException(nameof(buffer), "Buffer must not be negative.");

        var firstTransit = itinerary.Legs.FirstOrDefault(l => l.IsTransit);

        Instant firstDeparture;
        Duration walkToStop;
        if (firstTransit is null)
        {
            // No stop to catch: the walk is the trip.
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

    /// <summary>How much earlier than the latest leave time we accept for a simpler or safer trip.</summary>
    public static readonly Duration DefaultTolerance = Duration.FromMinutes(5);

    /// <summary>A walk-only journey much slower than the fastest ride is dropped; a short one, or one with no alternative, stays.</summary>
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

    /// <summary>The same lines at different times are one route: keep the one that leaves latest.</summary>
    private static List<LeavePlan> OneTripPerRoute(List<LeavePlan> plans) => plans
        .GroupBy(p => RouteKey(p.Itinerary))
        .Select(g => g.OrderByDescending(p => p.LeaveAt).First())
        .ToList();

    private static string RouteKey(Itinerary itinerary) =>
        string.Join('>', itinerary.Legs.Where(l => l.IsTransit).Select(l => $"{l.Mode}:{l.RouteShortName}"));

    private static Instant Max(Instant value, Instant? floor) => floor is { } f && f > value ? f : value;

    public static LeavePlan? Choose(IEnumerable<Itinerary> itineraries, Duration buffer, Instant arriveBy, Duration? tolerance = null, Instant? notBefore = null) =>
        Rank(itineraries, buffer, arriveBy, tolerance, notBefore).FirstOrDefault();

    /// <summary>When nothing arrives in time: the plan that gets there soonest, or null.</summary>
    public static LeavePlan? EarliestArrival(IEnumerable<Itinerary> itineraries, Duration buffer, Instant arriveBy, Instant? notBefore = null) =>
        itineraries
            .Select(i => Calculate(i, buffer, arriveBy, notBefore))
            .Where(p => notBefore is not { } floor || p.FirstDeparture - p.WalkToStop >= floor)
            .OrderBy(p => p.Itinerary.End)
            .ThenBy(p => p.Itinerary.Transfers)
            .FirstOrDefault();

    /// <summary>
    /// Every itinerary arriving by the deadline, best first. Among those leaving within the tolerance of the latest
    /// leave time the pick is: fewest transfers, then most slack, then least walking. The rest follow by leave time.
    /// Itineraries whose walk would have to start before notBefore are excluded.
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
