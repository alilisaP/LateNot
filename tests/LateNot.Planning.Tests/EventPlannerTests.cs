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

    private static Itinerary BusTrip(Instant departs) => new(
        departs - Duration.FromMinutes(10), departs + Duration.FromMinutes(20), Duration.FromMinutes(10), Duration.Zero, 0,
        [
            new Leg(LegMode.Walk, departs - Duration.FromMinutes(10), departs, departs - Duration.FromMinutes(10),
                new JourneyPlace("A", default, null), new JourneyPlace("Stop", default, "s1"), null, null, null),
            new Leg(LegMode.Bus, departs, departs + Duration.FromMinutes(20), departs,
                new JourneyPlace("Stop", default, "s1"), new JourneyPlace("B", default, "s2"), "160", "t1", null),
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

    private sealed class FakeSchedule(EventForPlanning evt, PlanningSettings settings, params PlaceInfo[] places) : IScheduleReader
    {
        public Task<EventForPlanning?> GetEventAsync(Guid eventId, CancellationToken ct = default)
            => Task.FromResult<EventForPlanning?>(eventId == evt.Id ? evt : null);

        public Task<PlaceInfo?> GetPlaceAsync(Guid placeId, CancellationToken ct = default)
            => Task.FromResult(places.FirstOrDefault(p => p.Id == placeId));

        public Task<PlanningSettings> GetSettingsAsync(CancellationToken ct = default) => Task.FromResult(settings);
    }

    private sealed class FakeJourneyPlanner(params Itinerary[] itineraries) : IJourneyPlanner
    {
        public JourneyRequest? LastRequest { get; private set; }

        public Task<IReadOnlyList<Itinerary>> PlanArriveByAsync(JourneyRequest request, CancellationToken ct = default)
        {
            LastRequest = request;
            return Task.FromResult<IReadOnlyList<Itinerary>>(itineraries);
        }
    }
}
