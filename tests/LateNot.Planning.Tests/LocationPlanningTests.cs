using LateNot.Planning.Contracts;
using LateNot.Planning.Domain;
using LateNot.Planning.Features;
using LateNot.Planning.Features.PlanEvent;
using LateNot.Schedule.Contracts;
using NodaTime;

namespace LateNot.Planning.Tests;

/// <summary>Planning from a point the user shared (their current position) instead of the default origin.</summary>
public class LocationPlanningTests
{
    private static readonly PlaceInfo Home = new(Guid.NewGuid(), "Home", 52.15, 21.03);
    private static readonly PlaceInfo Work = new(Guid.NewGuid(), "Work", 52.23, 21.00);
    private static readonly PlaceInfo Gym = new(Guid.NewGuid(), "Gym", 52.20, 21.05);
    private static readonly Instant Start = Instant.FromUtc(2026, 11, 24, 9, 15);
    private static readonly EventForPlanning Meeting = new(Guid.NewGuid(), "Meeting", Start, "Europe/Warsaw", ArriveEarlyMinutes: 10, Work); // arrive by 09:05

    private const double HereLat = 52.2100, HereLon = 21.0200;

    private static Instant At(int h, int m) => Instant.FromUtc(2026, 11, 24, h, m);
    private static readonly JourneyPlace Spot = new("X", default, "stop");

    private static Itinerary Trip(Instant walkStart, int walkMinutes, int rideMinutes, string tripId, string line)
    {
        var board = walkStart + Duration.FromMinutes(walkMinutes);
        return new Itinerary(walkStart, board + Duration.FromMinutes(rideMinutes), Duration.FromMinutes(walkMinutes), Duration.Zero, 0,
        [
            new Leg(LegMode.Walk, walkStart, board, walkStart, Spot, Spot, null, null, null),
            new Leg(LegMode.Tram, board, board + Duration.FromMinutes(rideMinutes), board, Spot, Spot, line, tripId, null),
        ]);
    }

    /// <summary>Walk 08:20-08:30, ride to 08:55: leave 08:15 with a 5 min buffer.</summary>
    private static Itinerary Tram() => Trip(At(8, 20), 10, 25, "T17", "17");

    /// <summary>Walk 08:35-08:40, ride to 09:00: a later alternative.</summary>
    private static Itinerary LaterTram() => Trip(At(8, 35), 5, 20, "T33", "33");

    private sealed class World
    {
        public FakeSchedule Schedule { get; } = new();
        public FakeJourneys Journeys { get; }
        public FakeLiveDelays Delays { get; } = new();

        public World(params Itinerary[] itineraries) => Journeys = new FakeJourneys(itineraries);

        public LeavePlanProvider Provider(Instant? now = null) =>
            new(new EventPlanner(Schedule, Journeys, null, Delays), now is { } n ? new FixedClock(n) : null);
    }

    [Fact]
    public async Task Plans_from_the_shared_point_and_names_it_your_location()
    {
        var world = new World(Tram());

        var status = await world.Provider().GetPlanStatusFromAsync(Meeting.Id, Start, HereLat, HereLon);

        Assert.Equal(new GeoPoint(HereLat, HereLon), world.Journeys.LastRequest!.From);
        Assert.Equal(new GeoPoint(Work.Latitude, Work.Longitude), world.Journeys.LastRequest.To);
        Assert.Equal("Your location", status.OnTime!.OriginName);
        Assert.Equal(At(8, 15), status.OnTime.LeaveAt);
    }

    [Fact]
    public async Task The_shared_point_wins_over_the_default_origin_and_over_chaining()
    {
        var world = new World(Tram());
        world.Schedule.Preceding = new PrecedingEvent(Guid.NewGuid(), "Gym session", At(7, 30), At(8, 30), Gym);

        var status = await world.Provider().GetPlanStatusFromAsync(Meeting.Id, Start, HereLat, HereLon);

        Assert.Equal(new GeoPoint(HereLat, HereLon), world.Journeys.LastRequest!.From);
        Assert.Null(status.OnTime!.Chain);
        Assert.Equal("Your location", status.OnTime.OriginName);
    }

    [Fact]
    public async Task Without_a_shared_point_the_default_origin_and_chaining_still_apply()
    {
        var world = new World(Tram());
        world.Schedule.Preceding = new PrecedingEvent(Guid.NewGuid(), "Gym session", At(7, 30), At(8, 0), Gym);

        var status = await world.Provider().GetPlanStatusAsync(Meeting.Id, Start);

        Assert.Equal(new GeoPoint(Gym.Latitude, Gym.Longitude), world.Journeys.LastRequest!.From);
        Assert.Equal("Gym session", status.OnTime!.Chain!.PreviousTitle);
    }

    [Fact]
    public async Task From_a_point_nothing_can_start_before_now()
    {
        // It is 08:22: the tram's walk began at 08:20, so only the later tram (walk 08:35) is possible.
        var world = new World(Tram(), LaterTram());

        var status = await world.Provider(now: At(8, 22)).GetPlanStatusFromAsync(Meeting.Id, Start, HereLat, HereLon);

        Assert.Equal("33", status.OnTime!.Steps[1].Line);
        Assert.True(status.OnTime.LeaveAt >= At(8, 22));
    }

    [Fact]
    public async Task Live_delays_apply_to_a_plan_from_a_point_too()
    {
        var world = new World(Tram());
        world.Delays.Late("T17", 14); // arrives 09:09, after the deadline of 09:05

        var status = await world.Provider().GetPlanStatusFromAsync(Meeting.Id, Start, HereLat, HereLon);

        Assert.Null(status.OnTime);
        Assert.Equal(At(9, 9), status.Late!.ArrivesAt);
    }

    [Fact]
    public async Task A_fallback_is_looked_up_from_the_shared_point()
    {
        var world = new World(Tram());
        world.Journeys.Later.Add(LaterTram());

        var status = await world.Provider().GetPlanStatusFromAsync(Meeting.Id, Start, HereLat, HereLon);

        Assert.Equal(new GeoPoint(HereLat, HereLon), world.Journeys.LastDepartAfterRequest!.From);
        Assert.NotNull(status.OnTime!.Fallback);
    }

    [Fact]
    public async Task An_unknown_event_gives_no_plan()
    {
        var status = await new World(Tram()).Provider().GetPlanStatusFromAsync(Guid.NewGuid(), Start, HereLat, HereLon);
        Assert.Equal(PlanStatus.Nothing, status);
    }

    [Fact]
    public async Task A_planner_failure_is_reported_as_unavailable()
    {
        var world = new World(Tram()) { };
        world.Journeys.Fail = true;

        await Assert.ThrowsAsync<LeavePlanUnavailableException>(
            () => world.Provider().GetPlanStatusFromAsync(Meeting.Id, Start, HereLat, HereLon));
    }

    [Fact]
    public async Task Nothing_arrives_in_time_from_far_away()
    {
        var status = await new World().Provider().GetPlanStatusFromAsync(Meeting.Id, Start, 50.0, 19.9); // another city: OTP finds nothing

        Assert.Equal(PlanStatus.Nothing, status);
    }

    private sealed class FixedClock(Instant now) : IClock
    {
        public Instant GetCurrentInstant() => now;
    }

    private sealed class FakeSchedule : IScheduleReader
    {
        public PrecedingEvent? Preceding { get; set; }

        public Task<EventForPlanning?> GetEventAsync(Guid eventId, Instant? occurrenceStart = null, CancellationToken ct = default)
            => Task.FromResult<EventForPlanning?>(eventId == Meeting.Id ? Meeting : null);

        // The default origin is the home; the Gym is only known as a previous event's place.
        public Task<PlaceInfo?> GetPlaceAsync(Guid placeId, CancellationToken ct = default) => Task.FromResult<PlaceInfo?>(Home);

        public Task<PlanningSettings> GetSettingsAsync(CancellationToken ct = default) => Task.FromResult(new PlanningSettings(Home.Id, 5));

        public Task<IReadOnlyList<EventForPlanning>> GetEventsStartingBetweenAsync(Instant from, Instant to, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<EventForPlanning>>([Meeting]);

        public Task<PrecedingEvent?> GetPrecedingEventAsync(Instant start, Duration within, CancellationToken ct = default)
            => Task.FromResult(Preceding);
    }

    private sealed class FakeJourneys(params Itinerary[] itineraries) : IJourneyPlanner
    {
        public JourneyRequest? LastRequest { get; private set; }
        public DepartAfterRequest? LastDepartAfterRequest { get; private set; }
        public List<Itinerary> Later { get; } = [];
        public bool Fail { get; set; }

        public Task<IReadOnlyList<Itinerary>> PlanArriveByAsync(JourneyRequest request, CancellationToken ct = default)
        {
            LastRequest = request;
            if (Fail) throw new JourneyPlanningException("OTP down");
            // Anything that starts far outside Warsaw has no journeys, like the real planner.
            return Task.FromResult<IReadOnlyList<Itinerary>>(request.From.Latitude < 51 ? [] : itineraries);
        }

        public Task<IReadOnlyList<Itinerary>> PlanDepartAfterAsync(DepartAfterRequest request, CancellationToken ct = default)
        {
            LastDepartAfterRequest = request;
            return Task.FromResult<IReadOnlyList<Itinerary>>(Later);
        }
    }
}
