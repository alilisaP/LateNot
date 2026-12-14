using LateNot.Live.Contracts;
using NodaTime;

namespace LateNot.Planning.Domain;

/// <param name="MinDelay">Smaller delays are noise and ignored.</param>
/// <param name="MaxDelay">Larger delays are capped: likely a mismatched vehicle.</param>
/// <param name="MaxReportAge">Older positions are not used.</param>
public sealed record LiveAdjustRules(Duration MinDelay, Duration MaxDelay, Duration MaxReportAge)
{
    public static readonly LiveAdjustRules Default = new(Duration.FromSeconds(60), Duration.FromMinutes(30), Duration.FromSeconds(120));
}

/// <summary>
/// Shifts transit legs whose vehicle is late by that delay (assuming it stays late), pushes later walks back and drops
/// itineraries with a missed connection. Early vehicles are ignored: they may wait at the stop.
/// </summary>
public static class LiveAdjuster
{
    public static IReadOnlyList<Itinerary> Apply(IEnumerable<Itinerary> itineraries, ILiveDelays delays, LiveAdjustRules? rules = null)
    {
        rules ??= LiveAdjustRules.Default;
        return itineraries.Select(i => Apply(i, delays, rules)).OfType<Itinerary>().ToList();
    }

    public static Itinerary? Apply(Itinerary itinerary, ILiveDelays delays, LiveAdjustRules rules)
    {
        var legs = new List<Leg>(itinerary.Legs.Count);
        Instant? cursor = null;
        var changed = false;

        foreach (var leg in itinerary.Legs)
        {
            if (leg.IsTransit)
            {
                var delay = DelayOf(leg, delays, rules);
                var adjusted = delay == Duration.Zero ? leg : leg with { Start = leg.Start + delay, End = leg.End + delay };
                if (cursor is { } free && adjusted.Start < free) return null;
                changed |= delay != Duration.Zero;
                legs.Add(adjusted);
                cursor = adjusted.End;
            }
            else
            {
                // A walk keeps its length but cannot start before the previous leg ends.
                var start = cursor is { } free && free > leg.Start ? free : leg.Start;
                var moved = start == leg.Start ? leg : leg with { Start = start, End = start + (leg.End - leg.Start) };
                changed |= !ReferenceEquals(moved, leg);
                legs.Add(moved);
                cursor = moved.End;
            }
        }

        if (!changed) return itinerary;

        var end = legs[^1].End;
        var moving = legs.Aggregate(Duration.Zero, (sum, l) => sum + (l.End - l.Start));
        var waiting = (end - itinerary.Start) - moving;
        return itinerary with { End = end, WaitingTime = waiting < Duration.Zero ? Duration.Zero : waiting, Legs = legs };
    }

    private static Duration DelayOf(Leg leg, ILiveDelays delays, LiveAdjustRules rules)
    {
        if (leg.TripId is null || delays.GetDelay(leg.TripId) is not { } live) return Duration.Zero;
        if (live.NotStarted || live.ReportAge > rules.MaxReportAge) return Duration.Zero;
        if (live.Delay < rules.MinDelay) return Duration.Zero;
        return live.Delay > rules.MaxDelay ? rules.MaxDelay : live.Delay;
    }
}
