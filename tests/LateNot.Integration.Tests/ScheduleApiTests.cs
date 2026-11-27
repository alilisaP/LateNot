using System.Net;
using System.Net.Http.Json;
using LateNot.Schedule.Features;
using LateNot.Schedule.Features.AddEvent;
using LateNot.Schedule.Features.AddPlace;

namespace LateNot.Integration.Tests;

public class ScheduleApiTests(LateNotApiFactory factory) : IClassFixture<LateNotApiFactory>
{
    private static readonly DateTimeOffset Thursday10_15 = new(2026, 3, 5, 9, 15, 0, TimeSpan.Zero); // 10:15 in Warsaw (CET)

    [Fact]
    public async Task Created_event_is_returned_when_listing_a_range_that_overlaps_it()
    {
        var client = factory.CreateClientFor(Guid.NewGuid());
        var place = await CreatePlace(client, "PJATK");
        await CreateEvent(client, place.Id, "Lecture", Thursday10_15);

        var events = await ListEvents(client, Thursday10_15.AddDays(-1), Thursday10_15.AddDays(1));

        var evt = Assert.Single(events);
        Assert.Equal("Lecture", evt.Title);
        Assert.Equal("PJATK", evt.PlaceName);
        Assert.Equal(Thursday10_15, evt.StartUtc);
        Assert.Equal("Europe/Warsaw", evt.TimeZoneId);
    }

    [Fact]
    public async Task Events_outside_the_requested_range_are_not_returned()
    {
        var client = factory.CreateClientFor(Guid.NewGuid());
        var place = await CreatePlace(client, "Gym");
        await CreateEvent(client, place.Id, "Workout", Thursday10_15);

        var events = await ListEvents(client, Thursday10_15.AddDays(2), Thursday10_15.AddDays(3));

        Assert.Empty(events);
    }

    [Fact]
    public async Task Place_round_trips_its_coordinates()
    {
        var client = factory.CreateClientFor(Guid.NewGuid());
        await CreatePlace(client, "Home", lat: 52.2297, lon: 21.0122);

        var places = await client.GetFromJsonAsync<PlaceResponse[]>("/places");

        var home = Assert.Single(places!);
        Assert.Equal(52.2297, home.Latitude, 6);
        Assert.Equal(21.0122, home.Longitude, 6);
    }

    [Fact]
    public async Task Invalid_event_returns_validation_problem()
    {
        var client = factory.CreateClientFor(Guid.NewGuid());
        var place = await CreatePlace(client, "Office");

        var response = await client.PostAsJsonAsync("/events", new AddEventRequest(
            "Bad", place.Id, Thursday10_15, Thursday10_15.AddHours(-1), "Europe/Warsaw"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Contains("End", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Invalid_place_returns_validation_problem()
    {
        var client = factory.CreateClientFor(Guid.NewGuid());

        var response = await client.PostAsJsonAsync("/places", new AddPlaceRequest("Nowhere", 123, 21, null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Users_cannot_see_each_others_places_or_events()
    {
        var alice = factory.CreateClientFor(Guid.NewGuid());
        var bob = factory.CreateClientFor(Guid.NewGuid());
        var place = await CreatePlace(alice, "Alice's home");
        await CreateEvent(alice, place.Id, "Alice's event", Thursday10_15);

        var bobPlaces = await bob.GetFromJsonAsync<PlaceResponse[]>("/places");
        var bobEvents = await ListEvents(bob, Thursday10_15.AddDays(-1), Thursday10_15.AddDays(1));
        var alicePlaces = await alice.GetFromJsonAsync<PlaceResponse[]>("/places");

        Assert.Empty(bobPlaces!);
        Assert.Empty(bobEvents);
        Assert.Single(alicePlaces!);
    }

    [Fact]
    public async Task User_cannot_attach_an_event_to_another_users_place()
    {
        var alice = factory.CreateClientFor(Guid.NewGuid());
        var bob = factory.CreateClientFor(Guid.NewGuid());
        var alicesPlace = await CreatePlace(alice, "Alice's home");

        var response = await bob.PostAsJsonAsync("/events", new AddEventRequest(
            "Sneaky", alicesPlace.Id, Thursday10_15, Thursday10_15.AddHours(1), "Europe/Warsaw"));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static async Task<PlaceResponse> CreatePlace(HttpClient client, string name, double lat = 52.22, double lon = 21.01)
    {
        var response = await client.PostAsJsonAsync("/places", new AddPlaceRequest(name, lat, lon, null));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PlaceResponse>())!;
    }

    private static async Task CreateEvent(HttpClient client, Guid placeId, string title, DateTimeOffset start)
    {
        var response = await client.PostAsJsonAsync("/events", new AddEventRequest(
            title, placeId, start, start.AddMinutes(90), "Europe/Warsaw", ArriveEarlyMinutes: 10));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
    }

    private static async Task<EventResponse[]> ListEvents(HttpClient client, DateTimeOffset from, DateTimeOffset to)
        => (await client.GetFromJsonAsync<EventResponse[]>(
            $"/events?from={from.UtcDateTime:O}&to={to.UtcDateTime:O}"))!;
}
