using LateNot.Planning.Contracts;
using LateNot.Planning.Domain;
using LateNot.Planning.Features;
using LateNot.Planning.Features.PlanEvent;
using LateNot.Schedule.Contracts;
using NodaTime;

namespace LateNot.Planning.Tests;

public class LeavePlanProviderTests
{
    private static readonly PlaceInfo Home = new(Guid.NewGuid(), "Home (Kolska 9B)", 52.25, 20.97);
    private static readonly PlaceInfo School = new(Guid.NewGuid(), "Warsaw IT School", 52.23, 21.00);
    private static readonly Instant Start = Instant.FromUtc(2026, 11, 30, 17, 30); // 18:30 Warsaw

    private static Instant At(int h, int m) => Instant.FromUtc(2026, 11, 30, h, m);

    private static Leg Leg(LegMode mode, Instant start, int minutes, string from, string? fromStop, string to, string? toStop,
        string? route = null, string? headsign = null) =>
        new(mode, start, start + Duration.FromMinutes(minutes), start,
            new JourneyPlace(from, default, fromStop), new JourneyPlace(to, default, toStop), route, route is null ? null : "trip", headsign);

    /// <summary>The real trip: walk to Stawki, tram 33 (towards Kielecka) to Rondo ONZ, walk to the destination.</summary>
    private static Itinerary Tram33() => new(At(16, 59), At(17, 27), Duration.FromMinutes(15), Duration.Zero, 0,
    [
        Leg(LegMode.Walk, At(17, 4), 9, "Origin", null, "Stawki", "s1"),
        Leg(LegMode.Tram, At(17, 13), 8, "Stawki", "s1", "Rondo ONZ", "s2", route: "33", headsign: "Kielecka"),
        Leg(LegMode.Walk, At(17, 21), 6, "Rondo ONZ", "s2", "Destination", null),
    ]);

    private static LeavePlanProvider Provider(params Itinerary[] itineraries) => new(new EventPlanner(
        new FakeSchedule(), new FakePlanner(itineraries)));

    [Fact]
    public async Task Maps_every_leg_to_a_step_in_order()
    {
        var info = await Provider(Tram33()).GetLeaveInfoAsync(FakeSchedule.EventId, Start);

        Assert.Equal(["Walk", "Tram", "Walk"], info!.Steps.Select(s => s.Mode));
        var tram = info.Steps[1];
        Assert.Equal("33", tram.Line);
        Assert.Equal("Kielecka", tram.Headsign);
        Assert.Equal("Stawki", tram.From);
        Assert.Equal("Rondo ONZ", tram.To);
        Assert.Equal(At(17, 13), tram.Start);
        Assert.Equal(At(17, 21), tram.End);
    }

    [Fact]
    public async Task Final_walk_ends_at_the_users_place_name_not_otps_generic_label()
    {
        var info = await Provider(Tram33()).GetLeaveInfoAsync(FakeSchedule.EventId, Start);

        Assert.Equal("Warsaw IT School", info!.Steps[^1].To);
        Assert.Equal("Stawki", info.Steps[0].To); // real stops keep their own names
    }

    [Fact]
    public async Task Carries_event_origin_times_and_zone()
    {
        var info = await Provider(Tram33()).GetLeaveInfoAsync(FakeSchedule.EventId, Start);

        Assert.Equal("Warsaw IT School Lesson", info!.EventTitle);
        Assert.Equal("Home (Kolska 9B)", info.OriginName);
        Assert.Equal("Europe/Warsaw", info.TimeZoneId);
        Assert.Equal(At(17, 27), info.ArrivesAt);
        Assert.Equal(Start, info.ArriveBy);
    }

    [Fact]
    public async Task Returns_null_when_nothing_arrives_in_time()
    {
        Assert.Null(await Provider().GetLeaveInfoAsync(FakeSchedule.EventId, Start));
    }

    [Fact]
    public async Task Planner_failure_becomes_the_contract_exception()
    {
        var provider = new LeavePlanProvider(new EventPlanner(new FakeSchedule(), new FakePlanner(throws: true)));

        await Assert.ThrowsAsync<LeavePlanUnavailableException>(() => provider.GetLeaveInfoAsync(FakeSchedule.EventId, Start));
    }

    [Fact]
    public async Task Includes_the_fallback_ride_and_when_it_arrives()
    {
        var next = new Itinerary(At(17, 7), At(17, 35), Duration.FromMinutes(15), Duration.Zero, 0,
        [
            Leg(LegMode.Walk, At(17, 7), 9, "Origin", null, "Stawki", "s1"),
            Leg(LegMode.Tram, At(17, 21), 8, "Stawki", "s1", "Rondo ONZ", "s2", route: "33", headsign: "Kielecka"),
            Leg(LegMode.Walk, At(17, 29), 6, "Rondo ONZ", "s2", "Destination", null),
        ]);
        var provider = new LeavePlanProvider(new EventPlanner(new FakeSchedule(), new FakePlanner([Tram33()], later: [Tram33(), next])));

        var info = await provider.GetLeaveInfoAsync(FakeSchedule.EventId, Start);

        var fallback = info!.Fallback!;
        Assert.Equal("33", fallback.FirstRide.Line);
        Assert.Equal(At(17, 21), fallback.FirstRide.Start);
        Assert.Equal(At(17, 35), fallback.ArrivesAt);
    }

    [Fact]
    public async Task Fallback_is_null_when_there_is_no_later_trip()
    {
        var info = await Provider(Tram33()).GetLeaveInfoAsync(FakeSchedule.EventId, Start);

        Assert.Null(info!.Fallback);
    }

    [Fact]
    public async Task Options_lists_every_journey_recommended_first_without_fallbacks()
    {
        var early = new Itinerary(At(16, 30), At(17, 0), Duration.FromMinutes(10), Duration.Zero, 0,
        [
            Leg(LegMode.Walk, At(16, 30), 5, "Origin", null, "Stop", "s9"),
            Leg(LegMode.Bus, At(16, 40), 20, "Stop", "s9", "Last", null, route: "160", headsign: "Centrum"),
        ]);
        var provider = Provider(early, Tram33());

        var options = await provider.GetOptionsAsync(FakeSchedule.EventId, Start);

        Assert.Equal(["33", "160"], options.Select(o => o.Steps.First(s => !s.IsWalk).Line));
        Assert.All(options, o => Assert.Null(o.Fallback));
    }

    [Fact]
    public async Task Options_is_empty_when_nothing_arrives_in_time()
    {
        Assert.Empty(await Provider().GetOptionsAsync(FakeSchedule.EventId, Start));
    }

    private sealed class FakeSchedule : IScheduleReader
    {
        public static readonly Guid EventId = Guid.NewGuid();

        private readonly EventForPlanning _event = new(EventId, "Warsaw IT School Lesson", Start, "Europe/Warsaw", 0, School);

        public Task<EventForPlanning?> GetEventAsync(Guid eventId, Instant? occurrenceStart = null, CancellationToken ct = default)
            => Task.FromResult<EventForPlanning?>(eventId == EventId && (occurrenceStart is null || occurrenceStart == Start) ? _event : null);

        public Task<IReadOnlyList<EventForPlanning>> GetEventsStartingBetweenAsync(Instant from, Instant to, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<EventForPlanning>>([_event]);

        public Task<PrecedingEvent?> GetPrecedingEventAsync(Instant start, Duration within, CancellationToken ct = default)
            => Task.FromResult<PrecedingEvent?>(null);

        public Task<PlaceInfo?> GetPlaceAsync(Guid placeId, CancellationToken ct = default)
            => Task.FromResult<PlaceInfo?>(placeId == Home.Id ? Home : null);

        public Task<PlanningSettings> GetSettingsAsync(CancellationToken ct = default)
            => Task.FromResult(new PlanningSettings(Home.Id, 5));
    }

    private sealed class FakePlanner(Itinerary[]? itineraries = null, bool throws = false, Itinerary[]? later = null) : IJourneyPlanner
    {
        public Task<IReadOnlyList<Itinerary>> PlanDepartAfterAsync(DepartAfterRequest request, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<Itinerary>>(later ?? []);

        public Task<IReadOnlyList<Itinerary>> PlanArriveByAsync(JourneyRequest request, CancellationToken ct = default)
            => throws
                ? throw new JourneyPlanningException("otp down")
                : Task.FromResult<IReadOnlyList<Itinerary>>(itineraries ?? []);
    }
}
