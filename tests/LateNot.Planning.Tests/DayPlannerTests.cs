using LateNot.Live.Contracts;
using LateNot.Planning.Domain;
using LateNot.Planning.Features.PlanEvent;
using LateNot.Planning.Features.Today;
using LateNot.Schedule.Contracts;
using NodaTime;

namespace LateNot.Planning.Tests;

public class DayPlannerTests
{
    // Tuesday 2026-12-08, 08:00 in Warsaw (UTC+1 in winter).
    private static readonly Instant Now = Instant.FromUtc(2026, 12, 8, 7, 0);
    private static readonly LocalDate Today = new(2026, 12, 8);
    private static readonly TimeSpan Cet = TimeSpan.FromHours(1);

    private static readonly PlaceInfo Home = new(Guid.NewGuid(), "Home", 52.15, 21.03);
    private static readonly PlaceInfo Work = new(Guid.NewGuid(), "PJATK", 52.23, 21.00);
    private static readonly JourneyPlace Spot = new("Stawki", default, "stop");

    private static Instant Utc(int h, int m) => Instant.FromUtc(2026, 12, 8, h, m);

    private static EventForPlanning Event(string title, Instant start, Instant? end = null, PlaceInfo? place = null) =>
        new(Guid.NewGuid(), title, start, "Europe/Warsaw", ArriveEarlyMinutes: 10, place ?? Work, end);

    /// <summary>Walk 08:20-08:30, tram 17 08:30-08:55 (UTC): leave 08:15 with a 5 min buffer, arrives 08:55.</summary>
    private static Itinerary Tram(string tripId = "T17", int walkStartMinute = 20)
    {
        var walk = Utc(8, walkStartMinute);
        var board = walk + Duration.FromMinutes(10);
        return new Itinerary(walk, board + Duration.FromMinutes(25), Duration.FromMinutes(10), Duration.Zero, 0,
        [
            new Leg(LegMode.Walk, walk, board, walk, new JourneyPlace("Home", default, null), Spot, null, null, null),
            new Leg(LegMode.Tram, board, board + Duration.FromMinutes(25), board, Spot, new JourneyPlace("PJATK stop", default, "s2"), "17", tripId, "Kielecka"),
        ]);
    }

    private sealed class World
    {
        public FakeSchedule Schedule { get; } = new();
        public FakeJourneys Journeys { get; } = new();
        public FakeLiveDelays Delays { get; } = new();
        public FakeAlerts Alerts { get; } = new();

        public DayPlanner Planner(Instant? now = null) =>
            new(Schedule, new EventPlanner(Schedule, Journeys, null, Delays), Alerts, new FixedClock(now ?? Now));
    }

    [Fact]
    public async Task An_empty_day_has_no_events_and_says_which_day_it_is()
    {
        var day = await new World().Planner().BuildAsync(Today);

        Assert.Empty(day.Events);
        Assert.Equal(new DateOnly(2026, 12, 8), day.Date);
        Assert.Equal("Europe/Warsaw", day.TimeZone);
        Assert.Equal(new DateTimeOffset(2026, 12, 8, 8, 0, 0, Cet), day.Now);
    }

    [Theory]
    [InlineData(2026, 12, 8, 2026, 12, 7, 23, 0, 2026, 12, 8, 23, 0)]    // an ordinary day: Warsaw midnight is 23:00 UTC
    [InlineData(2026, 3, 29, 2026, 3, 28, 23, 0, 2026, 3, 29, 22, 0)]    // clocks go forward: a 23-hour day
    [InlineData(2026, 10, 25, 2026, 10, 24, 22, 0, 2026, 10, 25, 23, 0)] // clocks go back: a 25-hour day
    public async Task The_day_is_the_Warsaw_calendar_day_whatever_its_length(
        int y, int mo, int d, int fy, int fmo, int fd, int fh, int fm, int ty, int tmo, int td, int th, int tm)
    {
        var world = new World();

        await world.Planner().BuildAsync(new LocalDate(y, mo, d));

        Assert.Equal(Instant.FromUtc(fy, fmo, fd, fh, fm), world.Schedule.LastFrom);
        Assert.Equal(Instant.FromUtc(ty, tmo, td, th, tm), world.Schedule.LastTo);
    }

    [Fact]
    public async Task Events_are_marked_upcoming_in_progress_or_over_and_only_upcoming_ones_are_planned()
    {
        var world = new World();
        world.Schedule.Events.AddRange([
            Event("Breakfast", Utc(5, 0), Utc(5, 30)),   // over
            Event("Workshop", Utc(6, 30), Utc(8, 30)),   // running
            Event("Lecture", Utc(9, 15), Utc(10, 15)),   // later today
        ]);
        world.Journeys.Itineraries.Add(Tram());

        var day = await world.Planner().BuildAsync(Today);

        Assert.Equal(["over", "inProgress", "upcoming"], day.Events.Select(e => e.State));
        Assert.Null(day.Events[0].Plan);
        Assert.Null(day.Events[1].Plan);
        Assert.NotNull(day.Events[2].Plan);
        Assert.Equal(1, world.Journeys.Calls);
    }

    [Fact]
    public async Task An_event_that_started_with_no_known_end_counts_as_over()
    {
        var world = new World();
        world.Schedule.Events.Add(Event("Mystery", Utc(6, 0), end: null));

        Assert.Equal("over", (await world.Planner().BuildAsync(Today)).Events.Single().State);
    }

    [Fact]
    public async Task Times_are_shown_in_the_zone_the_event_was_entered_in()
    {
        var world = new World();
        world.Schedule.Events.Add(Event("Lecture", Utc(9, 15), Utc(10, 15)));

        var evt = (await world.Planner().BuildAsync(Today)).Events.Single();

        Assert.Equal(new DateTimeOffset(2026, 12, 8, 10, 15, 0, Cet), evt.Start);
        Assert.Equal(new DateTimeOffset(2026, 12, 8, 11, 15, 0, Cet), evt.End);
        Assert.Equal("PJATK", evt.Place.Name);
    }

    [Fact]
    public async Task A_journey_that_arrives_in_time_is_on_time_with_its_rides()
    {
        var world = new World();
        world.Schedule.Events.Add(Event("Lecture", Utc(9, 15), Utc(10, 15)));
        world.Journeys.Itineraries.Add(Tram());

        var plan = (await world.Planner().BuildAsync(Today)).Events.Single().Plan!;

        Assert.Equal("onTime", plan.Status);
        Assert.Equal("Home", plan.OriginName);
        Assert.Equal(new DateTimeOffset(2026, 12, 8, 9, 15, 0, Cet), plan.LeaveAt);      // 08:30 - 10 walk - 5 buffer, UTC 08:15
        Assert.Equal(new DateTimeOffset(2026, 12, 8, 10, 5, 0, Cet), plan.ArriveBy);
        Assert.Equal(new DateTimeOffset(2026, 12, 8, 9, 55, 0, Cet), plan.ArrivesAt);
        Assert.Equal(10, plan.WalkMinutes);
        Assert.Equal(0, plan.Transfers);
        Assert.Equal(0, plan.DelayMinutes);
        Assert.Equal(0, plan.LateByMinutes);

        var ride = Assert.Single(plan.Rides);
        Assert.Equal(("Tram", "17", "Stawki"), (ride.Mode, ride.Line, ride.From));
        Assert.Equal(new DateTimeOffset(2026, 12, 8, 9, 30, 0, Cet), ride.Departs);
        Assert.Equal(0, ride.DelayMinutes);
    }

    [Fact]
    public async Task A_vehicle_running_late_makes_it_delayed_and_says_by_how_much()
    {
        var world = new World();
        world.Schedule.Events.Add(Event("Lecture", Utc(9, 15), Utc(10, 15)));
        world.Journeys.Itineraries.Add(Tram());
        world.Delays.Late("T17", 6);

        var plan = (await world.Planner().BuildAsync(Today)).Events.Single().Plan!;

        Assert.Equal("delayed", plan.Status);
        Assert.Equal(6, plan.DelayMinutes);
        Assert.Equal(6, plan.Rides.Single().DelayMinutes);
        Assert.Equal(new DateTimeOffset(2026, 12, 8, 9, 21, 0, Cet), plan.LeaveAt); // the user may leave 6 minutes later
    }

    [Fact]
    public async Task When_delays_make_every_journey_late_the_plan_says_late_and_by_how_much()
    {
        var world = new World();
        world.Schedule.Events.Add(Event("Lecture", Utc(9, 15), Utc(10, 15)));
        world.Journeys.Itineraries.Add(Tram());
        world.Delays.Late("T17", 14); // arrives 09:09 against a 09:05 deadline

        var plan = (await world.Planner().BuildAsync(Today)).Events.Single().Plan!;

        Assert.Equal("late", plan.Status);
        Assert.Equal(4, plan.LateByMinutes);
        Assert.NotNull(plan.LeaveAt);
        Assert.Single(plan.Rides);
    }

    [Fact]
    public async Task A_day_with_no_journey_in_time_says_no_route()
    {
        var world = new World();
        world.Schedule.Events.Add(Event("Lecture", Utc(9, 15), Utc(10, 15)));

        var plan = (await world.Planner().BuildAsync(Today)).Events.Single().Plan!;

        Assert.Equal("noRoute", plan.Status);
        Assert.Null(plan.LeaveAt);
        Assert.Empty(plan.Rides);
    }

    [Fact]
    public async Task Nothing_can_start_before_now_so_a_trip_already_under_way_is_no_route()
    {
        var world = new World();
        world.Schedule.Events.Add(Event("Lecture", Utc(9, 15), Utc(10, 15)));
        world.Journeys.Itineraries.Add(Tram()); // its walk starts 08:20 UTC

        var plan = (await world.Planner(now: Utc(8, 25)).BuildAsync(Today)).Events.Single().Plan!;

        Assert.Equal("noRoute", plan.Status);
    }

    [Fact]
    public async Task Without_a_default_origin_the_plan_says_so()
    {
        var world = new World();
        world.Schedule.DefaultOrigin = null;
        world.Schedule.Events.Add(Event("Lecture", Utc(9, 15), Utc(10, 15)));
        world.Journeys.Itineraries.Add(Tram());

        var plan = (await world.Planner().BuildAsync(Today)).Events.Single().Plan!;

        Assert.Equal("noOrigin", plan.Status);
        Assert.Equal(0, world.Journeys.Calls);
    }

    [Fact]
    public async Task Straight_after_an_event_at_the_same_place_there_is_nowhere_to_travel()
    {
        var world = new World();
        world.Schedule.Events.Add(Event("Lecture 2", Utc(9, 15), Utc(10, 15)));
        world.Schedule.Preceding = new PrecedingEvent(Guid.NewGuid(), "Lecture 1", Utc(7, 30), Utc(9, 0), Work);

        var plan = (await world.Planner().BuildAsync(Today)).Events.Single().Plan!;

        Assert.Equal("stayPut", plan.Status);
        Assert.True(plan.Chain!.StayPut);
        Assert.Equal("Lecture 1", plan.Chain.PreviousTitle);
        Assert.Equal(0, world.Journeys.Calls);
    }

    [Fact]
    public async Task Coming_from_another_place_the_plan_says_which_event_it_follows()
    {
        var world = new World();
        world.Schedule.Events.Add(Event("Lecture", Utc(9, 15), Utc(10, 15)));
        world.Schedule.Preceding = new PrecedingEvent(Guid.NewGuid(), "Gym", Utc(7, 30), Utc(8, 10), new PlaceInfo(Guid.NewGuid(), "Gym", 52.2, 21.05));
        world.Journeys.Itineraries.Add(Tram());

        var plan = (await world.Planner().BuildAsync(Today)).Events.Single().Plan!;

        Assert.Equal("onTime", plan.Status);
        Assert.Equal("Gym", plan.OriginName);
        Assert.Equal("Gym", plan.Chain!.PreviousTitle);
        Assert.False(plan.Chain.StayPut);
    }

    [Fact]
    public async Task When_the_planner_is_down_the_day_still_loads_and_it_is_asked_only_once()
    {
        var world = new World();
        world.Schedule.Events.AddRange([Event("A", Utc(9, 0), Utc(9, 30)), Event("B", Utc(11, 0), Utc(11, 30)), Event("C", Utc(13, 0), Utc(13, 30))]);
        world.Journeys.Fail = true;

        var day = await world.Planner().BuildAsync(Today);

        Assert.Equal(3, day.Events.Count);
        Assert.All(day.Events, e => Assert.Equal("unavailable", e.Plan!.Status));
        Assert.Equal(1, world.Journeys.Calls); // not once per event, each waiting for a timeout
    }

    [Fact]
    public async Task A_busy_day_is_planned_only_up_to_the_cap()
    {
        var world = new World();
        for (var i = 0; i < 15; i++) world.Schedule.Events.Add(Event($"E{i}", Utc(9, 0) + Duration.FromMinutes(i * 5), null));
        world.Journeys.Itineraries.Add(Tram());

        var day = await world.Planner().BuildAsync(Today);

        Assert.Equal(DayPlanner.MaxPlanned, day.Events.Count(e => e.Plan is not null));
        Assert.Equal(DayPlanner.MaxPlanned, world.Journeys.Calls);
        Assert.Equal(15, day.Events.Count);
        Assert.All(day.Events.Skip(DayPlanner.MaxPlanned), e => Assert.Null(e.Plan));
    }

    [Fact]
    public async Task Service_notices_on_the_lines_of_the_journey_are_listed_and_others_are_not()
    {
        var world = new World();
        world.Schedule.Events.Add(Event("Lecture", Utc(9, 15), Utc(10, 15)));
        world.Journeys.Itineraries.Add(Tram());
        world.Alerts.All.Add(new LineAlert("A/1", "Objazd tramwaju", "text", ["17"], "Other"));
        world.Alerts.All.Add(new LineAlert("A/2", "Inna linia", null, ["303"], "Other"));

        var plan = (await world.Planner().BuildAsync(Today)).Events.Single().Plan!;

        var alert = Assert.Single(plan.Alerts);
        Assert.Equal(("A/1", "Objazd tramwaju"), (alert.Id, alert.Header));
        Assert.Equal(["17"], alert.Lines);
        Assert.Equal(["17"], world.Alerts.LastLines);
    }

    [Fact]
    public async Task A_walk_only_journey_has_no_rides_and_no_alert_lookup()
    {
        var world = new World();
        world.Schedule.Events.Add(Event("Lecture", Utc(9, 15), Utc(10, 15)));
        var walk = Utc(8, 20);
        world.Journeys.Itineraries.Add(new Itinerary(walk, walk + Duration.FromMinutes(30), Duration.FromMinutes(30), Duration.Zero, 0,
            [new Leg(LegMode.Walk, walk, walk + Duration.FromMinutes(30), walk, new JourneyPlace("Home", default, null), new JourneyPlace("PJATK", default, null), null, null, null)]));

        var plan = (await world.Planner().BuildAsync(Today)).Events.Single().Plan!;

        Assert.Equal("onTime", plan.Status);
        Assert.Empty(plan.Rides);
        Assert.Equal(30, plan.WalkMinutes);
        Assert.Null(world.Alerts.LastLines);
    }

    private sealed class FixedClock(Instant now) : IClock
    {
        public Instant GetCurrentInstant() => now;
    }

    private sealed class FakeAlerts : ILiveAlerts
    {
        public List<LineAlert> All { get; } = [];
        public IReadOnlyCollection<string>? LastLines { get; private set; }

        public IReadOnlyList<LineAlert> GetAlertsForLines(IReadOnlyCollection<string> lines, Instant from, Instant to)
        {
            LastLines = lines;
            return All.Where(a => a.Lines.Any(lines.Contains)).ToList();
        }
    }

    private sealed class FakeSchedule : IScheduleReader
    {
        public List<EventForPlanning> Events { get; } = [];
        public Guid? DefaultOrigin { get; set; } = Home.Id;
        public PrecedingEvent? Preceding { get; set; }
        public Instant? LastFrom { get; private set; }
        public Instant? LastTo { get; private set; }

        public Task<IReadOnlyList<EventForPlanning>> GetEventsStartingBetweenAsync(Instant from, Instant to, CancellationToken ct = default)
        {
            (LastFrom, LastTo) = (from, to);
            return Task.FromResult<IReadOnlyList<EventForPlanning>>(Events.Where(e => e.StartUtc >= from && e.StartUtc < to).OrderBy(e => e.StartUtc).ToList());
        }

        public Task<EventForPlanning?> GetEventAsync(Guid eventId, Instant? occurrenceStart = null, CancellationToken ct = default)
            => Task.FromResult(Events.FirstOrDefault(e => e.Id == eventId && (occurrenceStart is null || e.StartUtc == occurrenceStart)));

        public Task<PlaceInfo?> GetPlaceAsync(Guid placeId, CancellationToken ct = default) => Task.FromResult<PlaceInfo?>(placeId == Home.Id ? Home : null);

        public Task<PlanningSettings> GetSettingsAsync(CancellationToken ct = default) => Task.FromResult(new PlanningSettings(DefaultOrigin, 5));

        public Task<PrecedingEvent?> GetPrecedingEventAsync(Instant start, Duration within, CancellationToken ct = default) => Task.FromResult(Preceding);
    }

    private sealed class FakeJourneys : IJourneyPlanner
    {
        public List<Itinerary> Itineraries { get; } = [];
        public bool Fail { get; set; }
        public int Calls { get; private set; }

        public Task<IReadOnlyList<Itinerary>> PlanArriveByAsync(JourneyRequest request, CancellationToken ct = default)
        {
            Calls++;
            if (Fail) throw new JourneyPlanningException("OTP down");
            return Task.FromResult<IReadOnlyList<Itinerary>>(Itineraries);
        }

        public Task<IReadOnlyList<Itinerary>> PlanDepartAfterAsync(DepartAfterRequest request, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<Itinerary>>([]);
    }
}
