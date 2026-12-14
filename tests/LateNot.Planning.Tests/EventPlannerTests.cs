using LateNot.Planning.Domain;
using LateNot.Planning.Features.PlanEvent;
using LateNot.Schedule.Contracts;
using NodaTime;

namespace LateNot.Planning.Tests;

public class EventPlannerTests
{
    private static readonly PlaceInfo Home = new(Guid.NewGuid(), "Home", 52.15, 21.03);
    private static readonly PlaceInfo Uni = new(Guid.NewGuid(), "Uni", 52.22, 21.01);
    private static readonly PlaceInfo Work = new(Guid.NewGuid(), "Work", 52.23, 21.00);

    private static readonly Instant Start = Instant.FromUtc(2026, 11, 24, 9, 15);
    private static readonly EventForPlanning Meeting = new(Guid.NewGuid(), "Meeting", Start, "Europe/Warsaw", ArriveEarlyMinutes: 10, Work);

    private static EventPlanner Planner(FakeSchedule schedule, FakeJourneyPlanner journeys) => new(schedule, journeys);

    private static Instant At(int h, int m) => Instant.FromUtc(2026, 11, 24, h, m);

    private static Itinerary BusTrip(Instant departs, string route = "160") => new(
        departs - Duration.FromMinutes(10), departs + Duration.FromMinutes(20), Duration.FromMinutes(10), Duration.Zero, 0,
        [
            new Leg(LegMode.Walk, departs - Duration.FromMinutes(10), departs, departs - Duration.FromMinutes(10),
                new JourneyPlace("A", default, null), new JourneyPlace("Stop", default, "s1"), null, null, null),
            new Leg(LegMode.Bus, departs, departs + Duration.FromMinutes(20), departs,
                new JourneyPlace("Stop", default, "s1"), new JourneyPlace("B", default, "s2"), route, "t1", null),
        ]);

    [Fact]
    public async Task Explicit_origin_is_used_over_the_default()
    {
        var schedule = new FakeSchedule(Meeting, new PlanningSettings(Home.Id, 5), Home, Uni);
        var journeys = new FakeJourneyPlanner(BusTrip(At(8, 30)));

        var outcome = await Planner(schedule, journeys).PlanAsync(Meeting.Id, Uni.Id);

        var planned = Assert.IsType<PlanOutcome.Planned>(outcome);
        Assert.Equal(Uni, planned.Origin);
        Assert.Equal(new GeoPoint(Uni.Latitude, Uni.Longitude), journeys.LastRequest!.From);
        Assert.Equal(new GeoPoint(Work.Latitude, Work.Longitude), journeys.LastRequest.To);
    }

    [Fact]
    public async Task Default_origin_is_used_when_none_is_given()
    {
        var schedule = new FakeSchedule(Meeting, new PlanningSettings(Home.Id, 5), Home);
        var journeys = new FakeJourneyPlanner(BusTrip(At(8, 30)));

        var outcome = await Planner(schedule, journeys).PlanAsync(Meeting.Id, null);

        Assert.Equal(Home, Assert.IsType<PlanOutcome.Planned>(outcome).Origin);
    }

    [Fact]
    public async Task Arrive_by_is_event_start_minus_arrive_early()
    {
        var schedule = new FakeSchedule(Meeting, new PlanningSettings(Home.Id, 5), Home);
        var journeys = new FakeJourneyPlanner(BusTrip(At(8, 30)));

        var planned = Assert.IsType<PlanOutcome.Planned>(await Planner(schedule, journeys).PlanAsync(Meeting.Id, null));

        Assert.Equal(At(9, 5), planned.ArriveBy);
        Assert.Equal(At(9, 5), journeys.LastRequest!.ArriveBy);
    }

    [Fact]
    public async Task Leave_time_uses_the_users_buffer()
    {
        var schedule = new FakeSchedule(Meeting, new PlanningSettings(Home.Id, 7), Home);
        var journeys = new FakeJourneyPlanner(BusTrip(At(8, 30))); // walk 10 min, bus at 08:30

        var planned = Assert.IsType<PlanOutcome.Planned>(await Planner(schedule, journeys).PlanAsync(Meeting.Id, null));

        Assert.Equal(At(8, 13), planned.Leave!.LeaveAt); // 08:30 - 10 - 7
    }

    [Fact]
    public async Task Leave_is_null_when_no_itinerary_arrives_in_time()
    {
        var schedule = new FakeSchedule(Meeting, new PlanningSettings(Home.Id, 5), Home);
        var journeys = new FakeJourneyPlanner(BusTrip(At(9, 0))); // arrives 09:20, after 09:05

        var planned = Assert.IsType<PlanOutcome.Planned>(await Planner(schedule, journeys).PlanAsync(Meeting.Id, null));

        Assert.Null(planned.Leave);
    }

    [Fact]
    public async Task No_origin_when_none_given_and_no_default()
    {
        var schedule = new FakeSchedule(Meeting, new PlanningSettings(null, 5), Home);

        var outcome = await Planner(schedule, new FakeJourneyPlanner()).PlanAsync(Meeting.Id, null);

        Assert.IsType<PlanOutcome.NoOrigin>(outcome);
    }

    [Fact]
    public async Task Unknown_explicit_origin_is_reported_as_not_found()
    {
        var schedule = new FakeSchedule(Meeting, new PlanningSettings(Home.Id, 5), Home);

        var outcome = await Planner(schedule, new FakeJourneyPlanner()).PlanAsync(Meeting.Id, Guid.NewGuid());

        Assert.IsType<PlanOutcome.OriginNotFound>(outcome);
    }

    [Fact]
    public async Task Unknown_event_is_reported_as_not_found()
    {
        var schedule = new FakeSchedule(Meeting, new PlanningSettings(Home.Id, 5), Home);

        var outcome = await Planner(schedule, new FakeJourneyPlanner()).PlanAsync(Guid.NewGuid(), null);

        Assert.IsType<PlanOutcome.EventNotFound>(outcome);
    }

    // --- fallback ("if you miss it") ---

    [Fact]
    public async Task Fallback_is_the_first_trip_whose_first_vehicle_leaves_after_the_planned_one()
    {
        var schedule = new FakeSchedule(Meeting, new PlanningSettings(Home.Id, 5), Home);
        var journeys = new FakeJourneyPlanner(BusTrip(At(8, 30)));            // catches the bus at 08:30
        var sooner = BusTrip(At(8, 30));                                      // same bus: not a fallback
        var next = BusTrip(At(8, 41));
        var afterThat = BusTrip(At(8, 52));
        journeys.Later.AddRange([afterThat, sooner, next]);                   // deliberately unordered
        var planner = Planner(schedule, journeys);
        var planned = Assert.IsType<PlanOutcome.Planned>(await planner.PlanAsync(Meeting.Id, null));

        var fallback = await planner.FindFallbackAsync(planned);

        Assert.Same(next, fallback);
    }

    [Fact]
    public async Task Fallback_search_starts_a_minute_after_the_planned_walk_would_have_started()
    {
        var schedule = new FakeSchedule(Meeting, new PlanningSettings(Home.Id, 5), Home);
        var journeys = new FakeJourneyPlanner(BusTrip(At(8, 30)));            // walk 10 min, so the walk starts 08:20
        var planner = Planner(schedule, journeys);
        var planned = Assert.IsType<PlanOutcome.Planned>(await planner.PlanAsync(Meeting.Id, null));

        await planner.FindFallbackAsync(planned);

        Assert.Equal(At(8, 21), journeys.LastDepartAfterRequest!.EarliestDeparture);
    }

    [Fact]
    public async Task Fallback_is_null_when_no_later_vehicle_exists()
    {
        var schedule = new FakeSchedule(Meeting, new PlanningSettings(Home.Id, 5), Home);
        var journeys = new FakeJourneyPlanner(BusTrip(At(8, 30)));
        journeys.Later.Add(BusTrip(At(8, 30)));
        var planner = Planner(schedule, journeys);
        var planned = Assert.IsType<PlanOutcome.Planned>(await planner.PlanAsync(Meeting.Id, null));

        Assert.Null(await planner.FindFallbackAsync(planned));
    }

    [Fact]
    public async Task Fallback_failure_does_not_fail_the_plan()
    {
        var schedule = new FakeSchedule(Meeting, new PlanningSettings(Home.Id, 5), Home);
        var journeys = new FakeJourneyPlanner(BusTrip(At(8, 30))) { DepartAfterFails = true };
        var planner = Planner(schedule, journeys);
        var planned = Assert.IsType<PlanOutcome.Planned>(await planner.PlanAsync(Meeting.Id, null));

        Assert.Null(await planner.FindFallbackAsync(planned));
        Assert.NotNull(planned.Leave);
    }

    [Fact]
    public async Task Planned_exposes_every_option_with_the_recommendation_first()
    {
        var schedule = new FakeSchedule(Meeting, new PlanningSettings(Home.Id, 5), Home);
        var early = BusTrip(At(8, 10), route: "17");
        var late = BusTrip(At(8, 30));
        var planner = Planner(schedule, new FakeJourneyPlanner(early, late));

        var planned = Assert.IsType<PlanOutcome.Planned>(await planner.PlanAsync(Meeting.Id, null));

        Assert.Equal([late, early], planned.Options.Select(o => o.Itinerary));
        Assert.Same(late, planned.Leave!.Itinerary);
    }

    // --- chaining: leaving straight from the previous event ---

    /// <summary>The lecture at Uni ends 08:50; the meeting at Work (09:15, arrive 10 min early) follows.</summary>
    private static PrecedingEvent Lecture(Instant? ends = null, PlaceInfo? place = null) =>
        new(Guid.NewGuid(), "Lecture", At(7, 20), ends ?? At(8, 50), place ?? Uni);

    [Fact]
    public async Task Starts_from_the_previous_events_place_when_it_ends_just_before()
    {
        var schedule = new FakeSchedule(Meeting, new PlanningSettings(Home.Id, 5), Home, Uni) { Preceding = Lecture() };
        var journeys = new FakeJourneyPlanner(BusTrip(At(8, 55)));
        var planned = Assert.IsType<PlanOutcome.Planned>(await Planner(schedule, journeys).PlanAsync(Meeting.Id, null));

        Assert.Equal(Uni.Id, planned.Origin.Id);
        Assert.Equal(Uni.Latitude, journeys.LastRequest!.From.Latitude);
        var chain = Assert.IsType<ChainLink>(planned.Chain);
        Assert.Equal("Lecture", chain.PreviousTitle);
        Assert.Equal(At(8, 50), chain.EndsAt);
        Assert.False(chain.StayPut);
        Assert.Equal(EventPlanner.ChainWindow, schedule.AskedWithin);
    }

    [Fact]
    public async Task Does_not_chain_when_nothing_precedes_the_event()
    {
        var schedule = new FakeSchedule(Meeting, new PlanningSettings(Home.Id, 5), Home);
        var planned = Assert.IsType<PlanOutcome.Planned>(await Planner(schedule, new FakeJourneyPlanner(BusTrip(At(8, 30)))).PlanAsync(Meeting.Id, null));

        Assert.Equal(Home.Id, planned.Origin.Id);
        Assert.Null(planned.Chain);
    }

    [Fact]
    public async Task An_explicit_origin_beats_chaining()
    {
        var schedule = new FakeSchedule(Meeting, new PlanningSettings(Home.Id, 5), Home, Uni) { Preceding = Lecture() };
        var planned = Assert.IsType<PlanOutcome.Planned>(
            await Planner(schedule, new FakeJourneyPlanner(BusTrip(At(8, 30)))).PlanAsync(Meeting.Id, Home.Id));

        Assert.Equal(Home.Id, planned.Origin.Id);
        Assert.Null(planned.Chain);
    }

    [Fact]
    public async Task Chaining_needs_no_default_origin()
    {
        var schedule = new FakeSchedule(Meeting, new PlanningSettings(null, 5), Uni) { Preceding = Lecture() };

        var outcome = await Planner(schedule, new FakeJourneyPlanner(BusTrip(At(8, 55)))).PlanAsync(Meeting.Id, null);

        Assert.IsType<PlanOutcome.Planned>(outcome);
    }

    [Fact]
    public async Task A_trip_that_would_have_to_start_before_the_previous_event_ends_is_not_offered()
    {
        // The bus at 08:30 needs a 10 min walk from 08:20, but the lecture only ends at 08:50.
        var schedule = new FakeSchedule(Meeting, new PlanningSettings(Home.Id, 5), Uni) { Preceding = Lecture() };
        var journeys = new FakeJourneyPlanner(BusTrip(At(8, 30)), BusTrip(At(8, 58)));

        var planned = Assert.IsType<PlanOutcome.Planned>(await Planner(schedule, journeys).PlanAsync(Meeting.Id, null));

        // 08:58 + 20 min = 09:18 is after the 09:05 deadline, so nothing is feasible.
        Assert.Empty(planned.Options);
    }

    [Fact]
    public async Task The_leave_time_is_never_before_the_previous_event_ends()
    {
        // Bus at 09:00 for 20 min arrives 09:20; deadline is 09:05 -> use an event with more room instead.
        var late = Meeting with { StartUtc = At(9, 40) };            // deadline 09:30
        var schedule = new FakeSchedule(late, new PlanningSettings(Home.Id, 5), Uni) { Preceding = Lecture() };
        var journeys = new FakeJourneyPlanner(BusTrip(At(9, 0)));    // walk 08:50-09:00, ride 09:00-09:20

        var planned = Assert.IsType<PlanOutcome.Planned>(await Planner(schedule, journeys).PlanAsync(late.Id, null));

        // 09:00 - 10 min walk - 5 min buffer would be 08:45, but the lecture ends at 08:50.
        Assert.Equal(At(8, 50), planned.Leave!.LeaveAt);
    }

    [Fact]
    public async Task Staying_at_the_same_place_needs_no_journey()
    {
        var schedule = new FakeSchedule(Meeting, new PlanningSettings(Home.Id, 5), Home, Work) { Preceding = Lecture(place: Work) };
        var journeys = new FakeJourneyPlanner(BusTrip(At(8, 30)));

        var planned = Assert.IsType<PlanOutcome.Planned>(await Planner(schedule, journeys).PlanAsync(Meeting.Id, null));

        Assert.True(planned.Chain!.StayPut);
        Assert.Empty(planned.Options);
        Assert.Null(journeys.LastRequest);   // OTP was never asked
    }

    private sealed class FakeSchedule(EventForPlanning evt, PlanningSettings settings, params PlaceInfo[] places) : IScheduleReader
    {
        public PrecedingEvent? Preceding { get; set; }
        public Duration? AskedWithin { get; private set; }

        public Task<PrecedingEvent?> GetPrecedingEventAsync(Instant start, Duration within, CancellationToken ct = default)
        {
            AskedWithin = within;
            return Task.FromResult(Preceding);
        }

        public Task<EventForPlanning?> GetEventAsync(Guid eventId, Instant? occurrenceStart = null, CancellationToken ct = default)
            => Task.FromResult<EventForPlanning?>(eventId == evt.Id && (occurrenceStart is null || occurrenceStart == evt.StartUtc) ? evt : null);

        public Task<PlaceInfo?> GetPlaceAsync(Guid placeId, CancellationToken ct = default)
            => Task.FromResult(places.FirstOrDefault(p => p.Id == placeId));

        public Task<PlanningSettings> GetSettingsAsync(CancellationToken ct = default) => Task.FromResult(settings);

        public Task<IReadOnlyList<EventForPlanning>> GetEventsStartingBetweenAsync(Instant from, Instant to, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<EventForPlanning>>([evt]);
    }

    private sealed class FakeJourneyPlanner(params Itinerary[] itineraries) : IJourneyPlanner
    {
        public JourneyRequest? LastRequest { get; private set; }
        public DepartAfterRequest? LastDepartAfterRequest { get; private set; }
        public List<Itinerary> Later { get; } = [];
        public bool DepartAfterFails { get; set; }

        public Task<IReadOnlyList<Itinerary>> PlanDepartAfterAsync(DepartAfterRequest request, CancellationToken ct = default)
        {
            LastDepartAfterRequest = request;
            return DepartAfterFails
                ? throw new JourneyPlanningException("otp down")
                : Task.FromResult<IReadOnlyList<Itinerary>>(Later);
        }

        public Task<IReadOnlyList<Itinerary>> PlanArriveByAsync(JourneyRequest request, CancellationToken ct = default)
        {
            LastRequest = request;
            return Task.FromResult<IReadOnlyList<Itinerary>>(itineraries);
        }
    }
}
