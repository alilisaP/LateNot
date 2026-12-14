using System.Net;
using System.Net.Http.Json;
using LateNot.Planning.Domain;
using LateNot.Planning.Features.PlanEvent;
using LateNot.Schedule.Features;
using LateNot.Schedule.Features.AddEvent;
using LateNot.Schedule.Features.AddPlace;
using LateNot.Schedule.Features.Settings;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NodaTime;
using PlaceResponse = LateNot.Schedule.Features.PlaceResponse;

namespace LateNot.Integration.Tests;

public class PlanApiTests : IClassFixture<LateNotApiFactory>
{
    private static readonly DateTimeOffset EventStart = new(2026, 11, 24, 9, 15, 0, TimeSpan.Zero);
    private readonly FakePlanner _planner = new();
    private readonly WebApplicationFactory<Program> _factory;

    public PlanApiTests(LateNotApiFactory factory)
    {
        _factory = factory.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        {
            s.RemoveAll<IJourneyPlanner>();
            s.AddSingleton<IJourneyPlanner>(_planner);
        }));
    }

    private HttpClient ClientFor(Guid userId)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add(LateNotApiFactory.UserHeader, userId.ToString());
        return client;
    }

    [Fact]
    public async Task Plans_from_the_default_origin_and_returns_the_leave_time()
    {
        var client = ClientFor(Guid.NewGuid());
        var home = await CreatePlace(client, "Home");
        var uni = await CreatePlace(client, "Uni");
        await client.PutAsJsonAsync("/settings", new SettingsRequest(home.Id, 5));
        var evt = await CreateEvent(client, uni.Id, arriveEarly: 10);
        _planner.Result = [BusTrip(departs: Instant.FromUtc(2026, 11, 24, 8, 30))];

        var plan = await client.GetFromJsonAsync<PlanResponse>($"/events/{evt.Id}/plan");

        Assert.Equal(EventStart.AddMinutes(-10), plan!.ArriveBy);
        Assert.Equal("Home", plan.Origin.Name);
        Assert.Equal("Uni", plan.Destination.Name);
        Assert.Equal(new DateTimeOffset(2026, 11, 24, 8, 15, 0, TimeSpan.Zero), plan.Leave!.LeaveAt); // 08:30 - 10 walk - 5 buffer
        Assert.Equal(10, plan.Leave.WalkToStopMinutes);
        Assert.Equal(5, plan.Leave.BufferMinutes);
        Assert.Contains(plan.Leave.Legs, l => l.Mode == "Bus" && l.Route == "160");
    }

    [Fact]
    public async Task Lists_every_journey_that_arrives_in_time_with_the_recommended_one_first()
    {
        var client = ClientFor(Guid.NewGuid());
        var home = await CreatePlace(client, "Home");
        var uni = await CreatePlace(client, "Uni");
        await client.PutAsJsonAsync("/settings", new SettingsRequest(home.Id, 5));
        var evt = await CreateEvent(client, uni.Id, arriveEarly: 10);
        _planner.Result = [BusTrip(Instant.FromUtc(2026, 11, 24, 8, 0), route: "17"), BusTrip(Instant.FromUtc(2026, 11, 24, 8, 30))];

        var plan = await client.GetFromJsonAsync<PlanResponse>($"/events/{evt.Id}/plan");

        Assert.Equal(2, plan!.Options!.Count);
        Assert.Equal(plan.Leave!.LeaveAt, plan.Options[0].LeaveAt);          // the recommended journey is also Leave
        Assert.True(plan.Options[0].LeaveAt >= plan.Options[1].LeaveAt);     // the later leave time comes first
        Assert.All(plan.Options, o => Assert.Contains(o.Legs, l => l.Mode == "Bus" && l.Geometry is not null));
    }

    [Fact]
    public async Task Walking_legs_use_the_users_place_names_not_otps_generic_labels()
    {
        var client = ClientFor(Guid.NewGuid());
        var home = await CreatePlace(client, "Home");
        var uni = await CreatePlace(client, "Uni");
        var evt = await CreateEvent(client, uni.Id);
        _planner.Result = [BusTrip(Instant.FromUtc(2026, 11, 24, 8, 30), firstFrom: "Origin", lastTo: "Destination")];

        var plan = await client.GetFromJsonAsync<PlanResponse>($"/events/{evt.Id}/plan?fromPlaceId={home.Id}");

        var legs = plan!.Leave!.Legs;
        Assert.Equal("Home", legs[0].From);
        Assert.Equal("Uni", legs[^1].To);
        Assert.Equal("Stop", legs[0].To);   // real stops keep their own names
    }

    [Fact]
    public async Task Times_are_returned_in_the_events_time_zone()
    {
        var client = ClientFor(Guid.NewGuid());
        var home = await CreatePlace(client, "Home");
        var uni = await CreatePlace(client, "Uni");
        var evt = await CreateEvent(client, uni.Id);
        _planner.Result = [BusTrip(Instant.FromUtc(2026, 11, 24, 8, 30))];

        var plan = await client.GetFromJsonAsync<PlanResponse>($"/events/{evt.Id}/plan?fromPlaceId={home.Id}");

        Assert.Equal(TimeSpan.FromHours(1), plan!.EventStart.Offset);        // CET in November
        Assert.Equal(TimeSpan.FromHours(1), plan.Leave!.LeaveAt.Offset);
        Assert.Equal(new TimeSpan(9, 15, 0), plan.Leave.LeaveAt.TimeOfDay);   // 08:15Z is 09:15 in Warsaw
    }

    [Fact]
    public async Task Explicit_from_place_overrides_the_default_origin()
    {
        var client = ClientFor(Guid.NewGuid());
        var home = await CreatePlace(client, "Home");
        var work = await CreatePlace(client, "Work", lat: 52.30);
        var uni = await CreatePlace(client, "Uni");
        await client.PutAsJsonAsync("/settings", new SettingsRequest(home.Id, 5));
        var evt = await CreateEvent(client, uni.Id);
        _planner.Result = [BusTrip(Instant.FromUtc(2026, 11, 24, 8, 30))];

        var plan = await client.GetFromJsonAsync<PlanResponse>($"/events/{evt.Id}/plan?fromPlaceId={work.Id}");

        Assert.Equal("Work", plan!.Origin.Name);
        Assert.Equal(52.30, _planner.LastRequest!.From.Latitude, 6);
    }

    [Fact]
    public async Task Plans_the_requested_occurrence_of_a_recurring_event()
    {
        var client = ClientFor(Guid.NewGuid());
        var home = await CreatePlace(client, "Home");
        var uni = await CreatePlace(client, "Uni");
        var weekly = await client.PostAsJsonAsync("/events", new AddEventRequest(
            "Lecture", uni.Id, EventStart, EventStart.AddMinutes(90), "Europe/Warsaw", RecurrenceRule: "FREQ=WEEKLY"));
        var evt = (await weekly.Content.ReadFromJsonAsync<EventResponse>())!;
        var nextWeek = EventStart.AddDays(7);
        _planner.Result = [BusTrip(Instant.FromUtc(2026, 12, 1, 8, 30))];

        var plan = await client.GetFromJsonAsync<PlanResponse>(
            $"/events/{evt.Id}/plan?fromPlaceId={home.Id}&at={Uri.EscapeDataString(nextWeek.UtcDateTime.ToString("O"))}");

        Assert.Equal(nextWeek, plan!.EventStart);
        Assert.Equal(Instant.FromDateTimeOffset(nextWeek), _planner.LastRequest!.ArriveBy);
    }

    [Fact]
    public async Task A_start_that_is_not_an_occurrence_returns_404()
    {
        var client = ClientFor(Guid.NewGuid());
        var home = await CreatePlace(client, "Home");
        var uni = await CreatePlace(client, "Uni");
        var evt = await CreateEvent(client, uni.Id);   // one-off

        var response = await client.GetAsync(
            $"/events/{evt.Id}/plan?fromPlaceId={home.Id}&at={Uri.EscapeDataString(EventStart.AddHours(1).UtcDateTime.ToString("O"))}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Plans_from_the_previous_events_place_when_it_ends_shortly_before()
    {
        var client = ClientFor(Guid.NewGuid());
        var home = await CreatePlace(client, "Home");
        var gym = await CreatePlace(client, "Gym", lat: 52.30);
        var uni = await CreatePlace(client, "Uni");
        await client.PutAsJsonAsync("/settings", new SettingsRequest(home.Id, 5));
        // The workout ends 08:15Z, exactly one hour (the chaining window) before the 09:15Z lecture.
        var gymStart = EventStart.AddMinutes(-110);
        await client.PostAsJsonAsync("/events", new AddEventRequest("Workout", gym.Id, gymStart, gymStart.AddMinutes(50), "Europe/Warsaw"));
        var evt = await CreateEvent(client, uni.Id);
        _planner.Result = [BusTrip(Instant.FromUtc(2026, 11, 24, 8, 40))];

        var plan = await client.GetFromJsonAsync<PlanResponse>($"/events/{evt.Id}/plan");

        Assert.Equal("Gym", plan!.Origin.Name);
        Assert.Equal(52.30, _planner.LastRequest!.From.Latitude, 6);
        Assert.Equal("Workout", plan.Chain!.PreviousTitle);
        Assert.False(plan.Chain.StayPut);
        Assert.Equal(gymStart.AddMinutes(50), plan.Chain.PreviousEndsAt);
    }

    [Fact]
    public async Task Falls_back_to_the_default_origin_when_the_previous_event_is_too_far_back()
    {
        var client = ClientFor(Guid.NewGuid());
        var home = await CreatePlace(client, "Home");
        var gym = await CreatePlace(client, "Gym", lat: 52.30);
        var uni = await CreatePlace(client, "Uni");
        await client.PutAsJsonAsync("/settings", new SettingsRequest(home.Id, 5));
        var gymStart = EventStart.AddHours(-4);   // ended about three hours before
        await client.PostAsJsonAsync("/events", new AddEventRequest("Workout", gym.Id, gymStart, gymStart.AddMinutes(50), "Europe/Warsaw"));
        var evt = await CreateEvent(client, uni.Id);
        _planner.Result = [BusTrip(Instant.FromUtc(2026, 11, 24, 8, 30))];

        var plan = await client.GetFromJsonAsync<PlanResponse>($"/events/{evt.Id}/plan");

        Assert.Equal("Home", plan!.Origin.Name);
        Assert.Null(plan.Chain);
    }

    [Fact]
    public async Task Returns_what_a_map_needs_to_draw_the_route()
    {
        var client = ClientFor(Guid.NewGuid());
        var home = await CreatePlace(client, "Home", lat: 52.25);
        var uni = await CreatePlace(client, "Uni", lat: 52.22);
        await client.PutAsJsonAsync("/settings", new SettingsRequest(home.Id, 5));
        var evt = await CreateEvent(client, uni.Id, arriveEarly: 10);
        _planner.Result = [BusTrip(departs: Instant.FromUtc(2026, 11, 24, 8, 30))];

        var plan = await client.GetFromJsonAsync<PlanResponse>($"/events/{evt.Id}/plan");

        Assert.Equal(52.25, plan!.Origin.Latitude);
        Assert.Equal(21.01, plan.Origin.Longitude);
        Assert.Equal(52.22, plan.Destination.Latitude);
        var legs = plan.Leave!.Legs;
        var bus = legs.Single(l => l.Mode == "Bus");
        Assert.Equal("_p~iF~ps|U_ulLnnqC", bus.Geometry);
        Assert.Equal(new PointResponse(52.23, 21.0), bus.FromPoint);
        Assert.Equal(new PointResponse(52.24, 21.02), bus.ToPoint);
        Assert.Null(legs[0].Geometry); // a leg without a recorded line says so instead of inventing one
    }

    [Fact]
    public async Task Two_events_at_the_same_place_need_no_journey()
    {
        var client = ClientFor(Guid.NewGuid());
        var home = await CreatePlace(client, "Home");
        var uni = await CreatePlace(client, "Uni");
        await client.PutAsJsonAsync("/settings", new SettingsRequest(home.Id, 5));
        var first = EventStart.AddMinutes(-90);
        await client.PostAsJsonAsync("/events", new AddEventRequest("Lecture 1", uni.Id, first, first.AddMinutes(60), "Europe/Warsaw"));
        var evt = await CreateEvent(client, uni.Id);   // Lecture, same place, 30 min later

        var plan = await client.GetFromJsonAsync<PlanResponse>($"/events/{evt.Id}/plan");

        Assert.Null(plan!.Leave);
        Assert.True(plan.Chain!.StayPut);
        Assert.Null(_planner.LastRequest);
    }

    [Fact]
    public async Task Without_any_origin_returns_422()
    {
        var client = ClientFor(Guid.NewGuid());
        var uni = await CreatePlace(client, "Uni");
        var evt = await CreateEvent(client, uni.Id);

        var response = await client.GetAsync($"/events/{evt.Id}/plan");

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task Unknown_event_returns_404()
    {
        var client = ClientFor(Guid.NewGuid());

        var response = await client.GetAsync($"/events/{Guid.NewGuid()}/plan");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Another_users_event_returns_404()
    {
        var alice = ClientFor(Guid.NewGuid());
        var bob = ClientFor(Guid.NewGuid());
        var uni = await CreatePlace(alice, "Uni");
        var evt = await CreateEvent(alice, uni.Id);

        var response = await bob.GetAsync($"/events/{evt.Id}/plan");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Planner_failure_returns_502()
    {
        var client = ClientFor(Guid.NewGuid());
        var home = await CreatePlace(client, "Home");
        var uni = await CreatePlace(client, "Uni");
        var evt = await CreateEvent(client, uni.Id);
        _planner.Failure = new JourneyPlanningException("otp down");

        var response = await client.GetAsync($"/events/{evt.Id}/plan?fromPlaceId={home.Id}");

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
    }

    [Fact]
    public async Task No_itinerary_in_time_returns_a_plan_without_leave()
    {
        var client = ClientFor(Guid.NewGuid());
        var home = await CreatePlace(client, "Home");
        var uni = await CreatePlace(client, "Uni");
        var evt = await CreateEvent(client, uni.Id);
        _planner.Result = [];

        var plan = await client.GetFromJsonAsync<PlanResponse>($"/events/{evt.Id}/plan?fromPlaceId={home.Id}");

        Assert.Null(plan!.Leave);
    }

    private static Itinerary BusTrip(Instant departs, string firstFrom = "Home", string lastTo = "Uni", string route = "160") => new(
        departs - Duration.FromMinutes(10), departs + Duration.FromMinutes(25), Duration.FromMinutes(15), Duration.Zero, 0,
        [
            new Leg(LegMode.Walk, departs - Duration.FromMinutes(10), departs, departs - Duration.FromMinutes(10),
                new JourneyPlace(firstFrom, default, null), new JourneyPlace("Stop", default, "s1"), null, null, null),
            new Leg(LegMode.Bus, departs, departs + Duration.FromMinutes(20), departs,
                new JourneyPlace("Stop", new GeoPoint(52.23, 21.0), "s1"), new JourneyPlace("Last stop", new GeoPoint(52.24, 21.02), "s2"), route, "t1", "Centrum",
                Geometry: "_p~iF~ps|U_ulLnnqC"),
            new Leg(LegMode.Walk, departs + Duration.FromMinutes(20), departs + Duration.FromMinutes(25), departs + Duration.FromMinutes(20),
                new JourneyPlace("Last stop", default, "s2"), new JourneyPlace(lastTo, default, null), null, null, null),
        ]);

    private static async Task<PlaceResponse> CreatePlace(HttpClient client, string name, double lat = 52.22)
    {
        var response = await client.PostAsJsonAsync("/places", new AddPlaceRequest(name, lat, 21.01, null));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PlaceResponse>())!;
    }

    private static async Task<EventResponse> CreateEvent(HttpClient client, Guid placeId, int arriveEarly = 0)
    {
        var response = await client.PostAsJsonAsync("/events", new AddEventRequest(
            "Lecture", placeId, EventStart, EventStart.AddMinutes(90), "Europe/Warsaw", arriveEarly));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<EventResponse>())!;
    }

    private sealed class FakePlanner : IJourneyPlanner
    {
        public IReadOnlyList<Itinerary> Result { get; set; } = [];
        public Exception? Failure { get; set; }
        public JourneyRequest? LastRequest { get; private set; }

        public Task<IReadOnlyList<Itinerary>> PlanDepartAfterAsync(DepartAfterRequest request, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<Itinerary>>([]);

        public Task<IReadOnlyList<Itinerary>> PlanArriveByAsync(JourneyRequest request, CancellationToken ct = default)
        {
            LastRequest = request;
            return Failure is null ? Task.FromResult(Result) : Task.FromException<IReadOnlyList<Itinerary>>(Failure);
        }
    }
}
