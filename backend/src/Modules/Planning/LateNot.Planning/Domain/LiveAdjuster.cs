using LateNot.Live.Contracts;
using NodaTime;

namespace LateNot.Planning.Domain;

/// <param name="MinDelay">Smaller delays are inside the estimate's noise (it is good to about a minute) and are ignored.</param>
/// <param name="MaxDelay">Larger values are more likely a mismatched vehicle than a real delay; they are capped, not trusted.</param>
/// <param name="MaxReportAge">A position older than this says little about the present, so its delay is not used.</param>
public sealed record LiveAdjustRules(Duration MinDelay, Duration MaxDelay, Duration MaxReportAge)
{
    public static readonly LiveAdjustRules Default = new(Duration.FromSeconds(60), Duration.FromMinutes(30), Duration.FromSeconds(120));
}

/// <summary>
/// Turns timetable itineraries into what is likely to happen now. OpenTripPlanner only knows the schedule (Warsaw publishes no
/// trip updates), so a late vehicle is invisible to it. Here every transit leg whose vehicle is known to be late is shifted by
/// that delay (the usual assumption: a vehicle that is 8 minutes late keeps being about 8 minutes late), walks that follow are
/// pushed back, and an itinerary whose next vehicle would leave before you get to it is dropped (a missed connection).
/// Only lateness is used: an early vehicle is not relied on, as it may well wait for its time at the stop.
/// </summary>
public static class LiveAdjuster
{
    public static IReadOnlyList<Itinerary> Apply(IEnumerable<Itinerary> itineraries, ILiveDelays delays, LiveAdjustRules? rules = null)
    {
        rules ??= LiveAdjustRules.Default;
        return itineraries.Select(i => Apply(i, delays, rules)).OfType<Itinerary>().ToList();
    }

    /// <summary>The itinerary with live delays applied, or null when a connection in it can no longer be made.</summary>
    public static Itinerary? Apply(Itinerary itinerary, ILiveDelays delays, LiveAdjustRules rules)
    {
        var legs = new List<Leg>(itinerary.Legs.Count);
        Instant? cursor = null; // when the traveller is free again, i.e. the previous leg's (adjusted) end
        var changed = false;

        foreach (var leg in itinerary.Legs)
        {
            if (leg.IsTransit)
            {
                var delay = DelayOf(leg, delays, rules);
                var adjusted = delay == Duration.Zero ? leg : leg with { Start = leg.Start + delay, End = leg.End + delay };
                if (cursor is { } free && adjusted.Start < free) return null; // arrives at the stop after the vehicle has left
                changed |= delay != Duration.Zero;
                legs.Add(adjusted);
                cursor = adjusted.End;
            }
            else
            {
                // A walk keeps its length but cannot begin before the previous leg ends.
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
