using System.Net;
using System.Net.Http.Json;
using LateNot.Schedule.Features;
using LateNot.Schedule.Features.AddEvent;
using LateNot.Schedule.Features.AddPlace;
using LateNot.Schedule.Features.EditPlace;
using LateNot.Schedule.Features.Settings;
using LateNot.Schedule.Infrastructure.Calendars;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LateNot.Integration.Tests;

/// <summary>Changing and removing places, and searching for an address to add one.</summary>
public class PlacesApiTests : IClassFixture<LateNotApiFactory>
{
    private readonly FakeGeocoder _geocoder = new();
    private readonly WebApplicationFactory<Program> _factory;

    public PlacesApiTests(LateNotApiFactory factory)
    {
        _factory = factory.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        {
            s.RemoveAll<IGeocoder>();
            s.AddSingleton<IGeocoder>(_geocoder);
        }));
    }

    private HttpClient NewUser()
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add(LateNotApiFactory.UserHeader, Guid.NewGuid().ToString());
        return client;
    }

    private static async Task<PlaceResponse> Create(HttpClient client, string name = "Home", double lat = 52.25, double lon = 20.97, string? address = null)
    {
        var response = await client.PostAsJsonAsync("/places", new AddPlaceRequest(name, lat, lon, address));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PlaceResponse>())!;
    }

    private static async Task UseInEvent(HttpClient client, Guid placeId, int count = 1)
    {
        for (var i = 0; i < count; i++)
        {
            var start = new DateTimeOffset(2026, 12, 10, 9 + i, 0, 0, TimeSpan.Zero);
            var created = await client.PostAsJsonAsync("/events", new AddEventRequest($"Event {i}", placeId, start, start.AddHours(1), "Europe/Warsaw"));
            Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        }
    }

    // ---- changing

    [Fact]
    public async Task A_place_can_be_renamed_moved_and_given_an_address()
    {
        var client = NewUser();
        var place = await Create(client, "Hom");

        var response = await client.PutAsJsonAsync($"/places/{place.Id}", new AddPlaceRequest("  Home  ", 52.2501, 20.9779, " Kolska 9B "));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = (await response.Content.ReadFromJsonAsync<PlaceResponse>())!;
        Assert.Equal(("Home", 52.2501, 20.9779, "Kolska 9B"), (updated.Name, updated.Latitude, updated.Longitude, updated.Address));

        var listed = Assert.Single((await client.GetFromJsonAsync<PlaceResponse[]>("/places"))!);
        Assert.Equal(("Home", 52.2501, "Kolska 9B"), (listed.Name, listed.Latitude, listed.Address));
    }

    [Fact]
    public async Task A_blank_address_clears_it()
    {
        var client = NewUser();
        var place = await Create(client, address: "Old address");

        var updated = await (await client.PutAsJsonAsync($"/places/{place.Id}", new AddPlaceRequest("Home", 52.25, 20.97, "  ")))
            .Content.ReadFromJsonAsync<PlaceResponse>();

        Assert.Null(updated!.Address);
    }

    [Theory]
    [InlineData("", 52.25, 20.97)]
    [InlineData("Home", 91, 20.97)]
    [InlineData("Home", 52.25, 181)]
    public async Task An_invalid_change_is_refused_and_leaves_the_place_alone(string name, double lat, double lon)
    {
        var client = NewUser();
        var place = await Create(client, "Keep me");

        var response = await client.PutAsJsonAsync($"/places/{place.Id}", new AddPlaceRequest(name, lat, lon, null));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("Keep me", Assert.Single((await client.GetFromJsonAsync<PlaceResponse[]>("/places"))!).Name);
    }

    [Fact]
    public async Task Changing_an_unknown_or_another_users_place_is_not_found()
    {
        var owner = NewUser();
        var place = await Create(owner);

        Assert.Equal(HttpStatusCode.NotFound, (await owner.PutAsJsonAsync($"/places/{Guid.NewGuid()}", new AddPlaceRequest("x", 1, 1, null))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await NewUser().PutAsJsonAsync($"/places/{place.Id}", new AddPlaceRequest("x", 1, 1, null))).StatusCode);
    }

    [Fact]
    public async Task The_list_says_how_many_events_happen_at_each_place()
    {
        var client = NewUser();
        var busy = await Create(client, "Busy");
        await Create(client, "Quiet");
        await UseInEvent(client, busy.Id, count: 3);

        var places = (await client.GetFromJsonAsync<PlaceResponse[]>("/places"))!.ToDictionary(p => p.Name);

        Assert.Equal(3, places["Busy"].EventCount);
        Assert.Equal(0, places["Quiet"].EventCount);
    }

    [Fact]
    public async Task Changing_a_place_keeps_its_events_and_reports_their_number()
    {
        var client = NewUser();
        var place = await Create(client, "Uni");
        await UseInEvent(client, place.Id, count: 2);

        var updated = (await (await client.PutAsJsonAsync($"/places/{place.Id}", new AddPlaceRequest("University", 52.2, 21.0, null)))
            .Content.ReadFromJsonAsync<PlaceResponse>())!;

        Assert.Equal(2, updated.EventCount);
    }

    // ---- deleting

    [Fact]
    public async Task A_place_nothing_happens_at_can_be_deleted()
    {
        var client = NewUser();
        var place = await Create(client);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/places/{place.Id}")).StatusCode);

        Assert.Empty((await client.GetFromJsonAsync<PlaceResponse[]>("/places"))!);
    }

    [Fact]
    public async Task A_place_with_events_cannot_be_deleted_and_the_reason_says_how_many()
    {
        var client = NewUser();
        var place = await Create(client);
        await UseInEvent(client, place.Id, count: 2);

        var response = await client.DeleteAsync($"/places/{place.Id}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("2 events happen here", await response.Content.ReadAsStringAsync());
        Assert.Single((await client.GetFromJsonAsync<PlaceResponse[]>("/places"))!);
    }

    [Fact]
    public async Task One_event_is_named_in_the_singular()
    {
        var client = NewUser();
        var place = await Create(client);
        await UseInEvent(client, place.Id);

        Assert.Contains("1 event happens here", await (await client.DeleteAsync($"/places/{place.Id}")).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Deleting_the_start_place_clears_the_setting_instead_of_failing()
    {
        var client = NewUser();
        var home = await Create(client);
        await client.PutAsJsonAsync("/settings", new SettingsRequest(home.Id, 5));

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/places/{home.Id}")).StatusCode);

        var settings = (await client.GetFromJsonAsync<SettingsResponse>("/settings"))!;
        Assert.Null(settings.DefaultOriginPlaceId);
        Assert.Equal(5, settings.BufferMinutes); // the rest of the settings stay
    }

    [Fact]
    public async Task Deleting_an_unknown_or_another_users_place_is_not_found_and_changes_nothing()
    {
        var owner = NewUser();
        var place = await Create(owner);

        Assert.Equal(HttpStatusCode.NotFound, (await owner.DeleteAsync($"/places/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await NewUser().DeleteAsync($"/places/{place.Id}")).StatusCode);
        Assert.Single((await owner.GetFromJsonAsync<PlaceResponse[]>("/places"))!);
    }

    // ---- searching for an address

    [Fact]
    public async Task Search_returns_the_candidates_for_the_user_to_choose_from()
    {
        _geocoder.Hits = [new GeocodedPlace("Warsaw IT School, Twarda, Warszawa", "Warsaw IT School", 52.2348, 20.9994), new GeocodedPlace("18, Twarda, Warszawa", null, 52.23, 21.0)];

        var results = await NewUser().GetFromJsonAsync<PlaceSearchResult[]>("/places/search?q=Twarda%2018");

        Assert.Equal(2, results!.Length);
        Assert.Equal(new PlaceSearchResult("Warsaw IT School, Twarda, Warszawa", "Warsaw IT School", 52.2348, 20.9994), results[0]);
        Assert.Null(results[1].Name);
        Assert.Equal("Twarda 18", _geocoder.LastQuery);
    }

    [Fact]
    public async Task Search_returns_at_most_five_candidates_and_an_empty_list_when_nothing_matches()
    {
        _geocoder.Hits = Enumerable.Range(0, 8).Select(i => new GeocodedPlace($"Place {i}", null, 52 + i * 0.01, 21)).ToList();
        Assert.Equal(5, (await NewUser().GetFromJsonAsync<PlaceSearchResult[]>("/places/search?q=place"))!.Length);

        _geocoder.Hits = [];
        Assert.Empty((await NewUser().GetFromJsonAsync<PlaceSearchResult[]>("/places/search?q=nowhere"))!);
    }

    [Theory]
    [InlineData("")]
    [InlineData("ab")]
    [InlineData("  a ")]
    public async Task Search_wants_at_least_three_characters(string q)
    {
        var response = await NewUser().GetAsync($"/places/search?q={Uri.EscapeDataString(q)}");

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Null(_geocoder.LastQuery); // the geocoder is never bothered with it
    }

    [Fact]
    public async Task Search_without_a_query_or_with_a_huge_one_is_refused()
    {
        var client = NewUser();
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync("/places/search")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.GetAsync($"/places/search?q={new string('x', 201)}")).StatusCode);
    }

    [Fact]
    public async Task When_the_geocoder_fails_the_search_says_so_and_suggests_coordinates()
    {
        _geocoder.Fail = true;

        var response = await NewUser().GetAsync("/places/search?q=Twarda");

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Contains("coordinates", await response.Content.ReadAsStringAsync());
    }

    private sealed class FakeGeocoder : IGeocoder
    {
        public IReadOnlyList<GeocodedPlace> Hits { get; set; } = [];
        public bool Fail { get; set; }
        public string? LastQuery { get; private set; }

        public Task<GeocodeResult?> GeocodeAsync(string query, CancellationToken ct = default) => Task.FromResult<GeocodeResult?>(null);

        public Task<IReadOnlyList<GeocodedPlace>> SearchAsync(string query, int limit, CancellationToken ct = default)
        {
            LastQuery = query;
            return Fail ? throw new GeocodingException("down") : Task.FromResult(Hits);
        }
    }
}
