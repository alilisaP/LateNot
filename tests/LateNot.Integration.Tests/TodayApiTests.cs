using System.Net;
using System.Net.Http.Json;
using LateNot.Planning.Domain;
using LateNot.Planning.Features.Today;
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

/// <summary>GET /today and /days/{date}: the day at a glance, through the real API and database, with OpenTripPlanner faked.</summary>
public class TodayApiTests : IClassFixture<LateNotApiFactory>
{
    private static readonly DateTimeZone Warsaw = DateTimeZoneProviders.Tzdb["Europe/Warsaw"];

    private readonly FakePlanner _planner = new();
    private readonly WebApplicationFactory<Program> _factory;

    public TodayApiTests(LateNotApiFactory factory)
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

    /// <summary>A day a few days ahead, so its events are still to come whatever time the test runs.</summary>
    private static LocalDate FutureDay(int daysAhead = 3) => SystemClock.Instance.GetCurrentInstant().InZone(Warsaw).Date.PlusDays(daysAhead);

    private static DateTimeOffset At(LocalDate day, int hour, int minute = 0) =>
        day.At(new LocalTime(hour, minute)).InZoneLeniently(Warsaw).ToDateTimeOffset();

    private static string Url(LocalDate day) => $"/days/{day:uuuu'-'MM'-'dd}";

    private static async Task<PlaceResponse> CreatePlace(HttpClient client, string name)
    {
        var response = await client.PostAsJsonAsync("/places", new AddPlaceRequest(name, 52.22, 21.01, null));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PlaceResponse>())!;
    }

    private static async Task CreateEvent(HttpClient client, Guid placeId, string title, DateTimeOffset start, int minutes = 60)
    {
        var response = await client.PostAsJsonAsync("/events", new AddEventRequest(title, placeId, start, start.AddMinutes(minutes), "Europe/Warsaw", 10));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    /// <summary>Walk 60..50 min before the event, bus 160 for 25 min: arrives well before the 10-minute-early deadline.</summary>
    private static Itinerary BusBefore(DateTimeOffset eventStart)
    {
        var board = Instant.FromDateTimeOffset(eventStart) - Duration.FromMinutes(50);
        var walkStart = board - Duration.FromMinutes(10);
        return new Itinerary(walkStart, board + Duration.FromMinutes(25), Duration.FromMinutes(10), Duration.Zero, 0,
        [
            new Leg(LegMode.Walk, walkStart, board, walkStart, new JourneyPlace("Home", default, null), new JourneyPlace("Stop", default, "s1"), null, null, null),
            new Leg(LegMode.Bus, board, board + Duration.FromMinutes(25), board, new JourneyPlace("Stop", default, "s1"), new JourneyPlace("Uni stop", default, "s2"), "160", "t1", "Centrum"),
        ]);
    }

    private static async Task<DayResponse> Get(HttpClient client, string url)
    {
        var response = await client.GetAsync(url);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<DayResponse>())!;
    }

    [Fact]
    public async Task A_day_lists_its_events_with_when_to_leave_and_what_to_take()
    {
        var client = ClientFor(Guid.NewGuid());
        var home = await CreatePlace(client, "Home");
        var uni = await CreatePlace(client, "Uni");
        await client.PutAsJsonAsync("/settings", new SettingsRequest(home.Id, 5));
        var day = FutureDay();
        await CreateEvent(client, uni.Id, "Lecture", At(day, 10));
        _planner.Result = [BusBefore(At(day, 10))];

        var result = await Get(client, Url(day));

        Assert.Equal(new DateOnly(day.Year, day.Month, day.Day), result.Date);
        var evt = Assert.Single(result.Events);
        Assert.Equal(("Lecture", "Uni", "upcoming"), (evt.Title, evt.Place.Name, evt.State));
        Assert.Equal(At(day, 10), evt.Start);
        Assert.Equal(At(day, 11), evt.End);

        var plan = evt.Plan!;
        Assert.Equal("onTime", plan.Status);
        Assert.Equal("Home", plan.OriginName);
        Assert.Equal(At(day, 8, 55), plan.LeaveAt);   // bus at 09:10, 10 min walk, 5 min buffer
        Assert.Equal(At(day, 9, 50), plan.ArriveBy);
        var ride = Assert.Single(plan.Rides);
        Assert.Equal(("Bus", "160", "Stop"), (ride.Mode, ride.Line, ride.From));
    }

    [Fact]
    public async Task Only_the_events_of_the_asked_day_are_listed_in_order()
    {
        var client = ClientFor(Guid.NewGuid());
        var place = await CreatePlace(client, "Uni");
        var day = FutureDay();
        await CreateEvent(client, place.Id, "Evening", At(day, 18));
        await CreateEvent(client, place.Id, "Morning", At(day, 8));
        await CreateEvent(client, place.Id, "Yesterday", At(day.PlusDays(-1), 12));
        await CreateEvent(client, place.Id, "Tomorrow", At(day.PlusDays(1), 12));
        await CreateEvent(client, place.Id, "Just before midnight", At(day, 23, 30));

        var result = await Get(client, Url(day));

        Assert.Equal(["Morning", "Evening", "Just before midnight"], result.Events.Select(e => e.Title));
    }

    [Fact]
    public async Task Without_a_default_origin_the_plan_says_so_instead_of_failing_the_day()
    {
        var client = ClientFor(Guid.NewGuid());
        var place = await CreatePlace(client, "Uni");
        var day = FutureDay();
        await CreateEvent(client, place.Id, "Lecture", At(day, 10));

        var plan = (await Get(client, Url(day))).Events.Single().Plan!;

        Assert.Equal("noOrigin", plan.Status);
        Assert.Null(plan.LeaveAt);
    }

    [Fact]
    public async Task When_the_journey_planner_is_down_the_day_still_loads()
    {
        var client = ClientFor(Guid.NewGuid());
        var home = await CreatePlace(client, "Home");
        var uni = await CreatePlace(client, "Uni");
        await client.PutAsJsonAsync("/settings", new SettingsRequest(home.Id, 5));
        var day = FutureDay();
        await CreateEvent(client, uni.Id, "Lecture", At(day, 10));
        _planner.Failure = new JourneyPlanningException("OTP down");

        var result = await Get(client, Url(day));

        Assert.Equal("unavailable", result.Events.Single().Plan!.Status);
        _planner.Failure = null;
    }

    [Fact]
    public async Task An_event_that_is_over_has_no_plan()
    {
        var client = ClientFor(Guid.NewGuid());
        var place = await CreatePlace(client, "Uni");
        var day = SystemClock.Instance.GetCurrentInstant().InZone(Warsaw).Date.PlusDays(-3);
        await CreateEvent(client, place.Id, "Old lecture", At(day, 10));

        var evt = (await Get(client, Url(day))).Events.Single();

        Assert.Equal("over", evt.State);
        Assert.Null(evt.Plan);
    }

    [Fact]
    public async Task One_user_never_sees_another_users_day()
    {
        var owner = ClientFor(Guid.NewGuid());
        var place = await CreatePlace(owner, "Uni");
        var day = FutureDay();
        await CreateEvent(owner, place.Id, "Private", At(day, 10));

        var stranger = await Get(ClientFor(Guid.NewGuid()), Url(day));

        Assert.Empty(stranger.Events);
    }

    [Fact]
    public async Task An_empty_day_is_an_empty_list_not_an_error()
    {
        var result = await Get(ClientFor(Guid.NewGuid()), Url(FutureDay(30)));
        Assert.Empty(result.Events);
    }

    [Theory]
    [InlineData("tomorrow")]
    [InlineData("2026-13-45")]
    [InlineData("08-12-2026")]
    public async Task A_date_that_is_not_yyyy_MM_dd_is_a_validation_problem(string date)
    {
        var response = await ClientFor(Guid.NewGuid()).GetAsync($"/days/{date}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("yyyy-MM-dd", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Today_is_the_current_warsaw_day_and_reports_the_server_time()
    {
        var before = SystemClock.Instance.GetCurrentInstant();

        var result = await Get(ClientFor(Guid.NewGuid()), "/today");

        var today = before.InZone(Warsaw).Date;
        Assert.InRange(result.Date.DayNumber - new DateOnly(today.Year, today.Month, today.Day).DayNumber, 0, 1); // across midnight
        Assert.Equal("Europe/Warsaw", result.TimeZone);
        Assert.InRange(Instant.FromDateTimeOffset(result.Now), before - Duration.FromSeconds(1), before + Duration.FromMinutes(1));
    }

    private sealed class FakePlanner : IJourneyPlanner
    {
        public IReadOnlyList<Itinerary> Result { get; set; } = [];
        public Exception? Failure { get; set; }

        public Task<IReadOnlyList<Itinerary>> PlanDepartAfterAsync(DepartAfterRequest request, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<Itinerary>>([]);

        public Task<IReadOnlyList<Itinerary>> PlanArriveByAsync(JourneyRequest request, CancellationToken ct = default)
            => Failure is null ? Task.FromResult(Result) : Task.FromException<IReadOnlyList<Itinerary>>(Failure);
    }
}
