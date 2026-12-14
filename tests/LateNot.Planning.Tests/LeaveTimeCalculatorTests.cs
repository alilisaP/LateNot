using LateNot.Planning.Domain;
using NodaTime;

namespace LateNot.Planning.Tests;

public class LeaveTimeCalculatorTests
{
    private static readonly Instant ArriveBy = Instant.FromUtc(2026, 11, 24, 9, 15);
    private static readonly GeoPoint Anywhere = new(52.2, 21.0);
    private static readonly JourneyPlace Place = new("X", Anywhere, null);

    private static Instant At(int hour, int minute) => Instant.FromUtc(2026, 11, 24, hour, minute);

    private static Leg Walk(Instant start, int minutes) =>
        new(LegMode.Walk, start, start + Duration.FromMinutes(minutes), start, Place, Place, null, null, null);

    private static Leg Ride(Instant start, int minutes, Duration? delay = null, string route = "160") =>
        new(LegMode.Bus, start + (delay ?? Duration.Zero), start + (delay ?? Duration.Zero) + Duration.FromMinutes(minutes),
            start, Place, Place, route, "trip", null);

    private static Itinerary Trip(int transfers, int walkMinutes, params Leg[] legs) =>
        new(legs[0].Start, legs[^1].End, Duration.FromMinutes(walkMinutes), Duration.Zero, transfers, legs);

    /// <summary>Walk 10 min, bus departs 08:30 for 30 min (arrives 09:00), walk 5 min to 09:05.</summary>
    private static Itinerary Standard() =>
        Trip(0, 15, Walk(At(8, 20), 10), Ride(At(8, 30), 30), Walk(At(9, 0), 5));

    [Fact]
    public void Leave_time_is_first_departure_minus_walk_minus_buffer()
    {
        var plan = LeaveTimeCalculator.Calculate(Standard(), Duration.FromMinutes(5), ArriveBy);

        Assert.Equal(At(8, 15), plan.LeaveAt);
        Assert.Equal(At(8, 30), plan.FirstDeparture);
        Assert.Equal(Duration.FromMinutes(10), plan.WalkToStop);
        Assert.Equal(Duration.FromMinutes(10), plan.Slack); // arrives 09:05, deadline 09:15
    }

    [Fact]
    public void Zero_buffer_leaves_exactly_when_the_walk_must_start()
    {
        var plan = LeaveTimeCalculator.Calculate(Standard(), Duration.Zero, ArriveBy);

        Assert.Equal(At(8, 20), plan.LeaveAt);
    }

    [Fact]
    public void Walk_to_stop_is_based_on_the_first_transit_departure_not_the_itinerary_start()
    {
        // OTP may start the itinerary early and pad with waiting: itinerary starts 08:00 but the walk only takes 10 min.
        var legs = new[] { Walk(At(8, 20), 10), Ride(At(8, 30), 30) };
        var itinerary = new Itinerary(At(8, 0), At(9, 0), Duration.FromMinutes(10), Duration.FromMinutes(20), 0, legs);

        var plan = LeaveTimeCalculator.Calculate(itinerary, Duration.Zero, ArriveBy);

        Assert.Equal(At(8, 20), plan.LeaveAt);
    }

    [Fact]
    public void Only_walking_before_the_first_transit_leg_counts()
    {
        // Trailing walk (5 min) and the second bus must not affect the leave time.
        var itinerary = Trip(1, 17,
            Walk(At(8, 25), 5), Ride(At(8, 30), 10), Walk(At(8, 40), 2), Ride(At(8, 45), 15), Walk(At(9, 0), 5));

        var plan = LeaveTimeCalculator.Calculate(itinerary, Duration.Zero, ArriveBy);

        Assert.Equal(At(8, 25), plan.LeaveAt);
        Assert.Equal(Duration.FromMinutes(5), plan.WalkToStop);
    }

    [Fact]
    public void Itinerary_without_a_leading_walk_leg_has_no_walk_to_stop()
    {
        var itinerary = Trip(0, 0, Ride(At(8, 30), 30));

        var plan = LeaveTimeCalculator.Calculate(itinerary, Duration.FromMinutes(3), ArriveBy);

        Assert.Equal(At(8, 27), plan.LeaveAt);
        Assert.Equal(Duration.Zero, plan.WalkToStop);
    }

    [Fact]
    public void Walk_only_itinerary_leaves_at_its_start_minus_buffer()
    {
        var itinerary = Trip(0, 25, Walk(At(8, 45), 25));

        var plan = LeaveTimeCalculator.Calculate(itinerary, Duration.FromMinutes(5), ArriveBy);

        Assert.Equal(At(8, 40), plan.LeaveAt);
        Assert.Equal(At(8, 45), plan.FirstDeparture);
        Assert.Equal(Duration.Zero, plan.WalkToStop);
    }

    [Fact]
    public void Real_time_delay_on_the_first_vehicle_moves_the_leave_time_later()
    {
        var onTime = Trip(0, 10, Walk(At(8, 20), 10), Ride(At(8, 30), 30));
        var delayed = Trip(0, 10, Walk(At(8, 20), 10), Ride(At(8, 30), 30, delay: Duration.FromMinutes(8)));

        var plan = LeaveTimeCalculator.Calculate(delayed, Duration.Zero, ArriveBy);

        Assert.Equal(LeaveTimeCalculator.Calculate(onTime, Duration.Zero, ArriveBy).LeaveAt + Duration.FromMinutes(8), plan.LeaveAt);
        Assert.Equal(At(8, 28), plan.LeaveAt);
    }

    [Fact]
    public void Negative_buffer_is_rejected()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            LeaveTimeCalculator.Calculate(Standard(), Duration.FromMinutes(-1), ArriveBy));
    }

    [Fact]
    public void Choose_prefers_the_latest_leave_time()
    {
        var early = Trip(0, 10, Walk(At(8, 0), 10), Ride(At(8, 10), 30));
        var late = Trip(2, 10, Walk(At(8, 30), 10), Ride(At(8, 40), 30));

        var chosen = LeaveTimeCalculator.Choose([early, late], Duration.Zero, ArriveBy);

        Assert.Same(late, chosen!.Itinerary);
    }

    [Fact]
    public void Choose_breaks_ties_by_fewer_transfers_then_less_walking()
    {
        var twoTransfers = Trip(2, 10, Walk(At(8, 20), 10), Ride(At(8, 30), 30, route: "A"));
        var oneTransferMoreWalking = Trip(1, 20, Walk(At(8, 20), 10), Ride(At(8, 30), 30, route: "B"));
        var oneTransferLessWalking = Trip(1, 12, Walk(At(8, 20), 10), Ride(At(8, 30), 30, route: "C"));

        var chosen = LeaveTimeCalculator.Choose(
            [twoTransfers, oneTransferMoreWalking, oneTransferLessWalking], Duration.Zero, ArriveBy);

        Assert.Same(oneTransferLessWalking, chosen!.Itinerary);
    }

    [Fact]
    public void Choose_ignores_itineraries_that_arrive_after_the_deadline()
    {
        var tooLate = Trip(0, 10, Walk(At(8, 50), 10), Ride(At(9, 0), 30)); // arrives 09:30
        var fine = Standard();

        var chosen = LeaveTimeCalculator.Choose([tooLate, fine], Duration.Zero, ArriveBy);

        Assert.Same(fine, chosen!.Itinerary);
    }

    [Fact]
    public void Choose_returns_null_when_nothing_arrives_in_time()
    {
        var tooLate = Trip(0, 10, Walk(At(8, 50), 10), Ride(At(9, 0), 30));

        Assert.Null(LeaveTimeCalculator.Choose([tooLate], Duration.Zero, ArriveBy));
        Assert.Null(LeaveTimeCalculator.Choose([], Duration.Zero, ArriveBy));
    }

    [Fact]
    public void Choose_accepts_an_itinerary_arriving_exactly_at_the_deadline()
    {
        var exact = Trip(0, 10, Walk(At(8, 35), 10), Ride(At(8, 45), 30)); // arrives 09:15

        var chosen = LeaveTimeCalculator.Choose([exact], Duration.Zero, ArriveBy);

        Assert.NotNull(chosen);
        Assert.Equal(Duration.Zero, chosen.Slack);
    }

    // --- ranking within the tolerance window ---

    [Fact]
    public void A_direct_trip_beats_a_trip_with_transfers_that_leaves_only_a_little_later()
    {
        var direct = Trip(0, 10, Walk(At(8, 20), 10), Ride(At(8, 30), 30));        // leaves 08:20, arrives 09:00
        var withTransfer = Trip(1, 10, Walk(At(8, 24), 10), Ride(At(8, 34), 30, route: "A"));  // leaves 08:24 (4 min later), arrives 09:04

        var chosen = LeaveTimeCalculator.Choose([withTransfer, direct], Duration.Zero, ArriveBy);

        Assert.Same(direct, chosen!.Itinerary);
    }

    [Fact]
    public void A_trip_that_leaves_far_later_wins_even_with_a_transfer()
    {
        var direct = Trip(0, 10, Walk(At(8, 0), 10), Ride(At(8, 10), 30));         // leaves 08:00
        var withTransfer = Trip(1, 10, Walk(At(8, 30), 10), Ride(At(8, 40), 30));  // leaves 08:30, 30 min later

        var chosen = LeaveTimeCalculator.Choose([direct, withTransfer], Duration.Zero, ArriveBy);

        Assert.Same(withTransfer, chosen!.Itinerary);
    }

    [Fact]
    public void Among_equally_simple_trips_in_the_window_the_one_with_more_slack_wins()
    {
        var tight = Trip(0, 10, Walk(At(8, 33), 10), Ride(At(8, 43), 30));   // leaves 08:33, arrives 09:13 (2 min slack)
        var safer = Trip(0, 10, Walk(At(8, 30), 10), Ride(At(8, 40), 30, route: "A"));   // leaves 08:30, arrives 09:10 (5 min slack)

        var chosen = LeaveTimeCalculator.Choose([tight, safer], Duration.Zero, ArriveBy);

        Assert.Same(safer, chosen!.Itinerary);
    }

    [Fact]
    public void Rank_lists_the_recommendation_first_then_the_rest_by_latest_leave_time()
    {
        var best = Trip(0, 10, Walk(At(8, 20), 10), Ride(At(8, 30), 30));
        var later = Trip(2, 10, Walk(At(8, 22), 10), Ride(At(8, 32), 30, route: "A"));   // within window, but 2 transfers
        var earlier = Trip(0, 10, Walk(At(7, 50), 10), Ride(At(8, 0), 30, route: "B"));

        var ranked = LeaveTimeCalculator.Rank([earlier, later, best], Duration.Zero, ArriveBy);

        Assert.Equal([best, later, earlier], ranked.Select(p => p.Itinerary));
    }

    [Fact]
    public void A_walk_that_takes_much_longer_than_the_fastest_ride_is_not_an_option()
    {
        var ride = Trip(1, 11, Walk(At(8, 20), 10), Ride(At(8, 30), 30));      // 50 min door to door
        var longWalk = Trip(0, 120, Walk(At(7, 15), 120));                      // 120 min on foot

        var ranked = LeaveTimeCalculator.Rank([longWalk, ride], Duration.Zero, ArriveBy);

        Assert.Equal([ride], ranked.Select(p => p.Itinerary));
    }

    [Fact]
    public void A_short_walk_stays_an_option_next_to_a_ride()
    {
        var ride = Trip(0, 10, Walk(At(8, 20), 10), Ride(At(8, 30), 30));      // 40 min
        var shortWalk = Trip(0, 45, Walk(At(8, 15), 45));                       // 45 min: not much slower

        var ranked = LeaveTimeCalculator.Rank([ride, shortWalk], Duration.Zero, ArriveBy);

        Assert.Equal(2, ranked.Count);
    }

    [Fact]
    public void A_long_walk_is_kept_when_it_is_all_there_is()
    {
        var longWalk = Trip(0, 90, Walk(At(7, 40), 90));

        var ranked = LeaveTimeCalculator.Rank([longWalk], Duration.Zero, ArriveBy);

        Assert.Equal([longWalk], ranked.Select(p => p.Itinerary));
    }

    [Fact]
    public void The_same_line_at_different_times_is_one_option_the_one_that_leaves_latest()
    {
        var tram17Early = Trip(0, 10, Walk(At(8, 10), 10), Ride(At(8, 20), 30, route: "17"));
        var tram17Late = Trip(0, 10, Walk(At(8, 20), 10), Ride(At(8, 30), 30, route: "17"));
        var tram19 = Trip(0, 10, Walk(At(8, 20), 10), Ride(At(8, 30), 30, route: "19"));

        var ranked = LeaveTimeCalculator.Rank([tram17Early, tram17Late, tram19], Duration.Zero, ArriveBy);

        Assert.Equal(2, ranked.Count);
        Assert.Contains(ranked, p => ReferenceEquals(p.Itinerary, tram17Late));
        Assert.DoesNotContain(ranked, p => ReferenceEquals(p.Itinerary, tram17Early));
    }

    [Fact]
    public void The_same_lines_in_another_order_or_with_another_line_are_different_options()
    {
        Itinerary TwoRides(string first, string second) =>
            Trip(1, 10, Walk(At(8, 20), 10), Ride(At(8, 30), 10, route: first), Ride(At(8, 45), 10, route: second));

        var ranked = LeaveTimeCalculator.Rank(
            [TwoRides("1", "M1"), TwoRides("M1", "1"), TwoRides("1", "11")], Duration.Zero, ArriveBy);

        Assert.Equal(3, ranked.Count);
    }

    [Fact]
    public void Rank_is_empty_when_nothing_arrives_in_time()
    {
        var tooLate = Trip(0, 10, Walk(At(8, 50), 10), Ride(At(9, 0), 30));

        Assert.Empty(LeaveTimeCalculator.Rank([tooLate], Duration.Zero, ArriveBy));
    }

    [Fact]
    public void A_zero_tolerance_goes_back_to_strictly_the_latest_leave_time()
    {
        var direct = Trip(0, 10, Walk(At(8, 20), 10), Ride(At(8, 30), 30));
        var withTransfer = Trip(1, 10, Walk(At(8, 24), 10), Ride(At(8, 34), 30));

        var chosen = LeaveTimeCalculator.Choose([direct, withTransfer], Duration.Zero, ArriveBy, tolerance: Duration.Zero);

        Assert.Same(withTransfer, chosen!.Itinerary);
    }

    // --- not before: the previous event keeps the user until a certain time ---

    [Fact]
    public void Leave_time_is_raised_to_the_earliest_possible_moment_to_set_off()
    {
        // Walk starts 08:20, buffer 5 -> 08:15; the user is free from 08:18.
        var plan = LeaveTimeCalculator.Calculate(Standard(), Duration.FromMinutes(5), ArriveBy, notBefore: At(8, 18));

        Assert.Equal(At(8, 18), plan.LeaveAt);
    }

    [Fact]
    public void A_floor_earlier_than_the_leave_time_changes_nothing()
    {
        var plan = LeaveTimeCalculator.Calculate(Standard(), Duration.FromMinutes(5), ArriveBy, notBefore: At(7, 0));

        Assert.Equal(At(8, 15), plan.LeaveAt);
    }

    [Fact]
    public void Rank_drops_trips_whose_walk_would_start_before_the_user_is_free()
    {
        var tooEarly = Trip(0, 10, Walk(At(8, 20), 10), Ride(At(8, 30), 30));   // must start walking 08:20
        var fine = Trip(0, 10, Walk(At(8, 35), 10), Ride(At(8, 45), 30));       // 08:35

        var ranked = LeaveTimeCalculator.Rank([tooEarly, fine], Duration.Zero, ArriveBy, notBefore: At(8, 30));

        Assert.Same(fine, Assert.Single(ranked).Itinerary);
    }

    [Fact]
    public void The_buffer_may_eat_into_the_time_after_the_previous_event_but_the_walk_may_not()
    {
        var trip = Trip(0, 10, Walk(At(8, 20), 10), Ride(At(8, 30), 30));   // walk starts 08:20, leave with buffer 08:15

        var ranked = LeaveTimeCalculator.Rank([trip], Duration.FromMinutes(5), ArriveBy, notBefore: At(8, 20));

        var plan = Assert.Single(ranked);
        Assert.Equal(At(8, 20), plan.LeaveAt);
    }
}
