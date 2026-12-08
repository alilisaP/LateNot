using LateNot.Live.Contracts;
using LateNot.Planning.Contracts;
using LateNot.Planning.Domain;
using LateNot.Planning.Features;
using LateNot.Planning.Features.PlanEvent;
using LateNot.Schedule.Contracts;
using NodaTime;

namespace LateNot.Planning.Tests;

internal sealed class FakeLiveDelays : ILiveDelays
{
    private readonly Dictionary<string, TripDelay> _delays = [];

    public FakeLiveDelays Late(string tripId, int minutes, int reportAgeSeconds = 10)
    {
        _delays[tripId] = new TripDelay(Duration.FromMinutes(minutes), false, Duration.FromSeconds(reportAgeSeconds));
        return this;
    }

    public FakeLiveDelays Set(string tripId, TripDelay delay)
    {
        _delays[tripId] = delay;
        return this;
    }

    public TripDelay? GetDelay(string tripId) => _delays.GetValueOrDefault(tripId);
}

public class LiveAdjusterTests
{
    private static Instant At(int h, int m) => Instant.FromUtc(2026, 11, 24, h, m);
    private static readonly JourneyPlace Spot = new("X", default, null);

    private static Leg Walk(Instant start, int minutes) =>
        new(LegMode.Walk, start, start + Duration.FromMinutes(minutes), start, Spot, Spot, null, null, null);

    private static Leg Ride(Instant start, int minutes, string trip, string line = "17", LegMode mode = LegMode.Tram) =>
        new(mode, start, start + Duration.FromMinutes(minutes), start, Spot, Spot, line, trip, null);

    private static Itinerary Of(params Leg[] legs) => new(
        legs[0].Start, legs[^1].End, Duration.FromMinutes(legs.Where(l => !l.IsTransit).Sum(l => (l.End - l.Start).TotalMinutes)),
        Duration.Zero, legs.Count(l => l.IsTransit) - 1, legs);

    /// <summary>Walk 08:00-08:10, tram T1 08:10-08:30, walk 08:30-08:32 (a transfer), bus T2 08:35-09:00, walk 09:00-09:05.</summary>
    private static Itinerary WithTransfer() => Of(
        Walk(At(8, 0), 10), Ride(At(8, 10), 20, "T1"), Walk(At(8, 30), 2), Ride(At(8, 35), 25, "T2", "160", LegMode.Bus), Walk(At(9, 0), 5));

    private static Itinerary Single() => Of(Walk(At(8, 0), 10), Ride(At(8, 10), 20, "T1"), Walk(At(8, 30), 5));

    private static Itinerary? Adjust(Itinerary itinerary, FakeLiveDelays delays) => LiveAdjuster.Apply(itinerary, delays, LiveAdjustRules.Default);

    [Fact]
    public void A_late_vehicle_shifts_its_leg_and_everything_after_it()
    {
        var result = Adjust(Single(), new FakeLiveDelays().Late("T1", 8))!;

        var ride = result.Legs[1];
        Assert.Equal(At(8, 18), ride.Start);
        Assert.Equal(At(8, 38), ride.End);
        Assert.Equal(At(8, 10), ride.ScheduledStart);
        Assert.Equal(Duration.FromMinutes(8), ride.Delay);
        Assert.Equal(At(8, 38), result.Legs[2].Start);   // the final walk starts when the ride ends
        Assert.Equal(At(8, 43), result.End);
        Assert.Equal(At(8, 0), result.Legs[0].Start);    // the walk to the stop is the user's own and does not move
    }

    [Fact]
    public void The_time_spent_waiting_is_recomputed()
    {
        var result = Adjust(Single(), new FakeLiveDelays().Late("T1", 8))!;

        // 08:00 to 08:43 is 43 min; 10 + 20 + 5 are moving, so 8 are waiting.
        Assert.Equal(Duration.FromMinutes(8), result.WaitingTime);
    }

    [Fact]
    public void An_itinerary_without_delays_is_returned_unchanged()
    {
        var itinerary = Single();
        Assert.Same(itinerary, Adjust(itinerary, new FakeLiveDelays()));
    }

    [Theory]
    [InlineData(-5)]   // early: not relied on
    [InlineData(0)]
    public void Early_or_on_time_vehicles_change_nothing(int minutes)
    {
        var itinerary = Single();
        Assert.Same(itinerary, Adjust(itinerary, new FakeLiveDelays().Late("T1", minutes)));
    }

    [Fact]
    public void A_delay_under_a_minute_is_noise()
    {
        var itinerary = Single();
        var delays = new FakeLiveDelays().Set("T1", new TripDelay(Duration.FromSeconds(45), false, Duration.FromSeconds(5)));

        Assert.Same(itinerary, Adjust(itinerary, delays));
    }

    [Fact]
    public void A_stale_report_is_not_used()
    {
        var itinerary = Single();
        Assert.Same(itinerary, Adjust(itinerary, new FakeLiveDelays().Late("T1", 10, reportAgeSeconds: 300)));
    }

    [Fact]
    public void A_vehicle_that_has_not_started_is_not_late()
    {
        var itinerary = Single();
        var delays = new FakeLiveDelays().Set("T1", new TripDelay(Duration.FromMinutes(10), NotStarted: true, Duration.FromSeconds(5)));

        Assert.Same(itinerary, Adjust(itinerary, delays));
    }

    [Fact]
    public void An_absurd_delay_is_capped()
    {
        var result = Adjust(Single(), new FakeLiveDelays().Late("T1", 120))!;
        Assert.Equal(Duration.FromMinutes(30), result.Legs[1].Delay);
    }

    [Fact]
    public void A_leg_without_a_trip_id_is_left_alone()
    {
        var noTrip = Single() with { Legs = Single().Legs.Select(l => l.IsTransit ? l with { TripId = null } : l).ToList() };
        Assert.Same(noTrip, Adjust(noTrip, new FakeLiveDelays().Late("T1", 10)));
    }

    [Fact]
    public void A_walk_only_itinerary_is_untouched()
    {
        var walk = Of(Walk(At(8, 0), 30));
        Assert.Same(walk, Adjust(walk, new FakeLiveDelays().Late("T1", 10)));
    }

    [Fact]
    public void A_small_delay_the_transfer_slack_absorbs_keeps_the_next_vehicle_on_time()
    {
        // T1 now ends 08:32, the walk ends 08:34, the bus still leaves at 08:35.
        var result = Adjust(WithTransfer(), new FakeLiveDelays().Late("T1", 2))!;

        Assert.Equal(At(8, 32), result.Legs[1].End);
        Assert.Equal(At(8, 32), result.Legs[2].Start);
        Assert.Equal(At(8, 34), result.Legs[2].End);
        Assert.Equal(At(8, 35), result.Legs[3].Start);
        Assert.Equal(At(9, 5), result.End); // the bus kept its schedule, so the arrival did not change
    }

    [Fact]
    public void A_delay_that_makes_the_transfer_impossible_drops_the_itinerary()
    {
        // T1 ends 08:34, the walk ends 08:36, the bus left at 08:35.
        Assert.Null(Adjust(WithTransfer(), new FakeLiveDelays().Late("T1", 4)));
    }

    [Fact]
    public void A_late_second_vehicle_moves_the_arrival()
    {
        var result = Adjust(WithTransfer(), new FakeLiveDelays().Late("T2", 6))!;

        Assert.Equal(At(8, 41), result.Legs[3].Start);
        Assert.Equal(At(9, 6), result.Legs[3].End);
        Assert.Equal(At(9, 11), result.End);
    }

    [Fact]
    public void A_late_first_vehicle_with_a_late_second_one_can_still_connect()
    {
        // T1 +4 would miss the bus on its own schedule, but the bus is 6 late too: it leaves 08:41, the walk ends 08:36.
        var result = Adjust(WithTransfer(), new FakeLiveDelays().Late("T1", 4).Late("T2", 6))!;

        Assert.Equal(At(8, 41), result.Legs[3].Start);
        Assert.Equal(At(9, 11), result.End);
    }

    [Fact]
    public void Apply_to_a_list_drops_the_broken_ones_and_keeps_the_rest()
    {
        var delays = new FakeLiveDelays().Late("T1", 4);
        var other = Of(Walk(At(8, 0), 10), Ride(At(8, 10), 30, "T9", "33"), Walk(At(8, 40), 5));

        var result = LiveAdjuster.Apply([WithTransfer(), other], delays);

        Assert.Same(other, Assert.Single(result));
    }
}

public class LiveReplanningTests
{
    private static readonly PlaceInfo Home = new(Guid.NewGuid(), "Home", 52.15, 21.03);
    private static readonly PlaceInfo Work = new(Guid.NewGuid(), "Work", 52.23, 21.00);
    private static readonly Instant Start = Instant.FromUtc(2026, 11, 24, 9, 15);
    private static readonly EventForPlanning Meeting = new(Guid.NewGuid(), "Meeting", Start, "Europe/Warsaw", ArriveEarlyMinutes: 10, Work); // arrive by 09:05

    private static Instant At(int h, int m) => Instant.FromUtc(2026, 11, 24, h, m);
    private static readonly JourneyPlace Spot = new("X", default, "stop");

    private static Itinerary Trip(Instant walkStart, int walkMinutes, int rideMinutes, string tripId, string line, LegMode mode)
    {
        var board = walkStart + Duration.FromMinutes(walkMinutes);
        return new Itinerary(walkStart, board + Duration.FromMinutes(rideMinutes), Duration.FromMinutes(walkMinutes), Duration.Zero, 0,
        [
            new Leg(LegMode.Walk, walkStart, board, walkStart, Spot, Spot, null, null, null),
            new Leg(mode, board, board + Duration.FromMinutes(rideMinutes), board, Spot, Spot, line, tripId, null),
        ]);
    }

    /// <summary>Tram 17: walk 08:20-08:30, ride to 08:55 (10 min to spare, leave 08:15 with a 5 min buffer).</summary>
    private static Itinerary Tram() => Trip(At(8, 20), 10, 25, "T17", "17", LegMode.Tram);

    /// <summary>Bus 160: walk 08:10-08:20, ride to 09:00 (5 min to spare, leave 08:05).</summary>
    private static Itinerary Bus() => Trip(At(8, 10), 10, 40, "T160", "160", LegMode.Bus);

    private static EventPlanner Planner(FakeLiveDelays delays, params Itinerary[] itineraries) =>
        new(new FakeSchedule(), new FakeJourneys(itineraries), null, delays);

    [Fact]
    public async Task Without_delays_the_tram_is_recommended()
    {
        var planned = (PlanOutcome.Planned)await Planner(new FakeLiveDelays(), Tram(), Bus()).PlanAsync(Meeting.Id, null);

        Assert.Equal("17", planned.Leave!.Itinerary.Legs[1].RouteShortName);
        Assert.Equal(At(8, 15), planned.Leave.LeaveAt);
        Assert.Null(planned.Late);
    }

    [Fact]
    public async Task A_small_delay_moves_the_leave_time_later()
    {
        var planned = (PlanOutcome.Planned)await Planner(new FakeLiveDelays().Late("T17", 6), Tram(), Bus()).PlanAsync(Meeting.Id, null);

        Assert.Equal("17", planned.Leave!.Itinerary.Legs[1].RouteShortName);
        Assert.Equal(At(8, 21), planned.Leave.LeaveAt); // 6 minutes later than before
        Assert.Equal(At(9, 1), planned.Leave.Itinerary.End);
    }

    [Fact]
    public async Task A_delay_that_makes_the_tram_late_switches_to_the_bus()
    {
        var planned = (PlanOutcome.Planned)await Planner(new FakeLiveDelays().Late("T17", 12), Tram(), Bus()).PlanAsync(Meeting.Id, null);

        // The tram would now arrive 09:07, after the deadline of 09:05.
        Assert.Equal("160", planned.Leave!.Itinerary.Legs[1].RouteShortName);
        Assert.Equal(At(8, 5), planned.Leave.LeaveAt);
        Assert.Null(planned.Late);
    }

    [Fact]
    public async Task When_every_journey_is_late_the_least_late_one_is_reported()
    {
        var delays = new FakeLiveDelays().Late("T17", 12).Late("T160", 12);

        var planned = (PlanOutcome.Planned)await Planner(delays, Tram(), Bus()).PlanAsync(Meeting.Id, null);

        Assert.Empty(planned.Options);
        Assert.Null(planned.Leave);
        Assert.Equal("17", planned.Late!.Itinerary.Legs[1].RouteShortName);
        Assert.Equal(At(9, 7), planned.Late.Itinerary.End);
    }

    [Fact]
    public async Task Nothing_is_reported_late_when_the_timetable_itself_has_no_journey()
    {
        var planned = (PlanOutcome.Planned)await Planner(new FakeLiveDelays()).PlanAsync(Meeting.Id, null);

        Assert.Empty(planned.Options);
        Assert.Null(planned.Late);
    }

    [Fact]
    public async Task A_trip_that_would_have_had_to_start_in_the_past_is_no_option()
    {
        // It is 08:18: the bus's walk began at 08:10, the tram's begins at 08:20.
        var planned = (PlanOutcome.Planned)await Planner(new FakeLiveDelays(), Tram(), Bus())
            .PlanAsync(Meeting.Id, null, notBeforeFloor: At(8, 18));

        var option = Assert.Single(planned.Options);
        Assert.Equal("17", option.Itinerary.Legs[1].RouteShortName);
        Assert.Equal(At(8, 18), option.LeaveAt); // the buffer eats into it; the walk is not earlier than now
    }

    [Fact]
    public async Task Too_late_to_set_off_for_any_trip_means_no_option_and_nothing_to_report_as_late()
    {
        var planned = (PlanOutcome.Planned)await Planner(new FakeLiveDelays(), Tram(), Bus())
            .PlanAsync(Meeting.Id, null, notBeforeFloor: At(8, 40));

        Assert.Empty(planned.Options);
        Assert.Null(planned.Late);
    }

    [Fact]
    public async Task The_fallback_trip_is_adjusted_for_delays_too()
    {
        var journeys = new FakeJourneys(Tram());
        journeys.Later.Add(Trip(At(8, 30), 10, 25, "T17b", "17", LegMode.Tram)); // the next tram: 08:40-09:05
        var planner = new EventPlanner(new FakeSchedule(), journeys, null, new FakeLiveDelays().Late("T17b", 5));
        var planned = (PlanOutcome.Planned)await planner.PlanAsync(Meeting.Id, null);

        var fallback = await planner.FindFallbackAsync(planned);

        Assert.Equal(At(8, 45), fallback!.Legs[1].Start);
    }

    [Fact]
    public async Task The_provider_reports_the_delay_on_the_step_and_in_the_status()
    {
        var provider = new LeavePlanProvider(Planner(new FakeLiveDelays().Late("T17", 6), Tram(), Bus()));

        var status = await provider.GetPlanStatusAsync(Meeting.Id, Start);

        var info = status.OnTime!;
        Assert.Null(status.Late);
        Assert.Equal(At(8, 21), info.LeaveAt);
        Assert.Equal(Duration.FromMinutes(6), info.Steps[1].Delay);
        Assert.Equal(Duration.Zero, info.Steps[0].Delay);
    }

    [Fact]
    public async Task The_provider_reports_a_late_plan_when_nothing_arrives_in_time()
    {
        var delays = new FakeLiveDelays().Late("T17", 12).Late("T160", 12);
        var provider = new LeavePlanProvider(Planner(delays, Tram(), Bus()));

        var status = await provider.GetPlanStatusAsync(Meeting.Id, Start);

        Assert.Null(status.OnTime);
        Assert.Equal(At(9, 7), status.Late!.ArrivesAt);
        Assert.True(status.Late.ArrivesAt > status.Late.ArriveBy);
        Assert.Null(await provider.GetLeaveInfoAsync(Meeting.Id, Start)); // the old call still means "nothing in time"
    }

    [Fact]
    public async Task The_provider_never_offers_a_trip_that_has_already_begun()
    {
        var provider = new LeavePlanProvider(Planner(new FakeLiveDelays(), Tram(), Bus()), new FixedClock(At(8, 18)));

        var status = await provider.GetPlanStatusAsync(Meeting.Id, Start);

        Assert.Equal(At(8, 18), status.OnTime!.LeaveAt);
        Assert.Equal("17", status.OnTime.Steps[1].Line);
    }

    [Fact]
    public async Task The_status_is_empty_for_an_unknown_event()
    {
        var provider = new LeavePlanProvider(Planner(new FakeLiveDelays(), Tram()));
        Assert.Equal(PlanStatus.Nothing, await provider.GetPlanStatusAsync(Guid.NewGuid(), Start));
    }

    [Fact]
    public void Earliest_arrival_prefers_the_soonest_end_among_startable_trips()
    {
        var late = new[] { Tram() with { End = At(9, 20) }, Bus() with { End = At(9, 10) } };

        Assert.Equal(At(9, 10), LeaveTimeCalculator.EarliestArrival(late, Duration.FromMinutes(5), At(9, 5))!.Itinerary.End);
        Assert.Null(LeaveTimeCalculator.EarliestArrival(late, Duration.FromMinutes(5), At(9, 5), notBefore: At(9, 0)));
        Assert.Null(LeaveTimeCalculator.EarliestArrival([], Duration.FromMinutes(5), At(9, 5)));
    }

    private sealed class FixedClock(Instant now) : IClock
    {
        public Instant GetCurrentInstant() => now;
    }

    private sealed class FakeSchedule : IScheduleReader
    {
        public Task<EventForPlanning?> GetEventAsync(Guid eventId, Instant? occurrenceStart = null, CancellationToken ct = default)
            => Task.FromResult<EventForPlanning?>(eventId == Meeting.Id ? Meeting : null);

        public Task<PlaceInfo?> GetPlaceAsync(Guid placeId, CancellationToken ct = default) => Task.FromResult<PlaceInfo?>(Home);

        public Task<PlanningSettings> GetSettingsAsync(CancellationToken ct = default) => Task.FromResult(new PlanningSettings(Home.Id, 5));

        public Task<IReadOnlyList<EventForPlanning>> GetEventsStartingBetweenAsync(Instant from, Instant to, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<EventForPlanning>>([Meeting]);

        public Task<PrecedingEvent?> GetPrecedingEventAsync(Instant start, Duration within, CancellationToken ct = default)
            => Task.FromResult<PrecedingEvent?>(null);
    }

    private sealed class FakeJourneys(params Itinerary[] itineraries) : IJourneyPlanner
    {
        public List<Itinerary> Later { get; } = [];

        public Task<IReadOnlyList<Itinerary>> PlanArriveByAsync(JourneyRequest request, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<Itinerary>>(itineraries);

        public Task<IReadOnlyList<Itinerary>> PlanDepartAfterAsync(DepartAfterRequest request, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<Itinerary>>(Later);
    }
}
