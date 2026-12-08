using System.Net;
using System.Net.Http.Json;
using LateNot.Schedule.Features;
using LateNot.Schedule.Features.AddPlace;
using LateNot.Schedule.Features.Calendars;
using LateNot.Schedule.Infrastructure;
using LateNot.Schedule.Infrastructure.Calendars;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NodaTime;

namespace LateNot.Integration.Tests;

public class CalendarApiTests : IClassFixture<LateNotApiFactory>
{
    private const string Secret = "SECRET-TOKEN-123";
    private const string FeedUrl = $"https://calendar.example.com/ical/{Secret}/basic.ics";

    private static readonly DateTime Tomorrow10 = DateTime.UtcNow.Date.AddDays(1).AddHours(10);

    private readonly FakeFeed _feed = new();
    private readonly FakeGeocoder _geocoder = new();
    private readonly LateNotApiFactory _baseFactory;
    private readonly WebApplicationFactory<Program> _factory;

    public CalendarApiTests(LateNotApiFactory factory)
    {
        _baseFactory = factory;
        _factory = factory.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        {
            s.RemoveAll<ICalendarFetcher>();
            s.RemoveAll<IGeocoder>();
            s.AddSingleton<ICalendarFetcher>(_feed);
            s.AddSingleton<IGeocoder>(_geocoder);
        }));
        _geocoder.Known["Twarda 18, 00-105 Warszawa"] = (52.2348, 20.9994);
        _geocoder.Known["Polna 40, Warszawa"] = (52.2184, 21.0149);
    }

    private HttpClient ClientFor(Guid userId, WebApplicationFactory<Program>? factory = null)
    {
        var client = (factory ?? _factory).CreateClient();
        client.DefaultRequestHeaders.Add(LateNotApiFactory.UserHeader, userId.ToString());
        return client;
    }

    // --- feed helpers ---

    private static string Stamp(DateTime utc) => utc.ToString("yyyyMMdd'T'HHmmss'Z'");

    private static string Vevent(string uid, string title, DateTime startUtc, string? location, int minutes = 60, params string[] extra) =>
        "BEGIN:VEVENT\r\n" +
        $"UID:{uid}\r\nSUMMARY:{title}\r\nDTSTART:{Stamp(startUtc)}\r\nDTEND:{Stamp(startUtc.AddMinutes(minutes))}\r\n" +
        (location is null ? "" : $"LOCATION:{location.Replace(",", "\\,")}\r\n") +
        string.Concat(extra.Select(x => x + "\r\n")) +
        "END:VEVENT\r\n";

    private static string Calendar(params string[] events) =>
        "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Test//EN\r\n" + string.Concat(events) + "END:VCALENDAR\r\n";

    private static async Task<CalendarResponse> Link(HttpClient client, string name = "School")
    {
        var response = await client.PostAsJsonAsync("/calendars", new LinkCalendarRequest(name, FeedUrl));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CalendarResponse>())!;
    }

    private static async Task<EventResponse[]> Events(HttpClient client) =>
        (await client.GetFromJsonAsync<EventResponse[]>(
            $"/events?from={DateTime.UtcNow.AddDays(-1):O}&to={DateTime.UtcNow.AddDays(60):O}"))!;

    private static async Task<CalendarResponse> Resync(HttpClient client, Guid id)
    {
        var response = await client.PostAsync($"/calendars/{id}/sync", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<CalendarResponse>())!;
    }

    // --- importing ---

    [Fact]
    public async Task Linking_imports_events_with_a_location_and_creates_the_place_with_coordinates()
    {
        var client = ClientFor(Guid.NewGuid());
        _feed.Text = Calendar(Vevent("a", "Lesson", Tomorrow10, "Warsaw IT School, Twarda 18, 00-105 Warszawa"));

        var linked = await Link(client);

        Assert.Equal(1, linked.EventCount);
        Assert.Equal(1, linked.Report!.Created);
        var evt = Assert.Single(await Events(client));
        Assert.Equal("Lesson", evt.Title);
        Assert.Equal(linked.Id, evt.SourceId);
        Assert.Equal(new DateTimeOffset(Tomorrow10, TimeSpan.Zero), evt.StartUtc);

        var place = Assert.Single((await client.GetFromJsonAsync<PlaceResponse[]>("/places"))!);
        Assert.Equal("Warsaw IT School", place.Name);
        Assert.Equal("Warsaw IT School, Twarda 18, 00-105 Warszawa", place.Address);
        Assert.Equal(52.2348, place.Latitude, 4);
        Assert.Equal(20.9994, place.Longitude, 4);
    }

    [Fact]
    public async Task Events_without_a_location_are_not_imported()
    {
        var client = ClientFor(Guid.NewGuid());
        _feed.Text = Calendar(
            Vevent("a", "Think", Tomorrow10, location: null),
            Vevent("b", "Dentist", Tomorrow10.AddHours(3), "Polna 40, Warszawa"));

        var linked = await Link(client);

        Assert.Equal(1, linked.Report!.SkippedNoLocation);
        Assert.Equal("Dentist", Assert.Single(await Events(client)).Title);
    }

    [Fact]
    public async Task A_location_the_geocoder_does_not_know_is_reported_and_its_event_skipped()
    {
        var client = ClientFor(Guid.NewGuid());
        _feed.Text = Calendar(Vevent("a", "Mystery", Tomorrow10, "Nowhere Street 99, Atlantis"));

        var linked = await Link(client);

        Assert.Equal(["Nowhere Street 99, Atlantis"], linked.UnresolvedLocations);
        Assert.Equal(0, linked.EventCount);
        Assert.Empty(await Events(client));
    }

    [Fact]
    public async Task An_existing_place_with_the_same_name_is_used_without_asking_the_geocoder()
    {
        var client = ClientFor(Guid.NewGuid());
        var home = await (await client.PostAsJsonAsync("/places", new AddPlaceRequest("Home", 52.25, 20.98, null))).Content.ReadFromJsonAsync<PlaceResponse>();
        _feed.Text = Calendar(Vevent("a", "Dinner", Tomorrow10, "home"));

        await Link(client);

        Assert.Equal(home!.Id, Assert.Single(await Events(client)).PlaceId);
        Assert.Empty(_geocoder.Queries);
        Assert.Single((await client.GetFromJsonAsync<PlaceResponse[]>("/places"))!);
    }

    [Fact]
    public async Task One_location_shared_by_many_events_is_looked_up_once_and_becomes_one_place()
    {
        var client = ClientFor(Guid.NewGuid());
        _feed.Text = Calendar(
            Vevent("a", "Mon", Tomorrow10, "Polna 40, Warszawa"),
            Vevent("b", "Tue", Tomorrow10.AddDays(1), "Polna 40,  Warszawa"),   // extra space: same place
            Vevent("c", "Wed", Tomorrow10.AddDays(2), "POLNA 40, WARSZAWA"));

        await Link(client);

        Assert.Equal(3, (await Events(client)).Length);
        Assert.Single((await client.GetFromJsonAsync<PlaceResponse[]>("/places"))!);
        Assert.Single(_geocoder.Queries);
    }

    [Fact]
    public async Task Coordinates_in_the_location_need_no_lookup()
    {
        var client = ClientFor(Guid.NewGuid());
        _feed.Text = Calendar(Vevent("a", "Meetup", Tomorrow10, "52.2297, 21.0122"));

        await Link(client);

        var place = Assert.Single((await client.GetFromJsonAsync<PlaceResponse[]>("/places"))!);
        Assert.Equal(52.2297, place.Latitude, 4);
        Assert.Equal(21.0122, place.Longitude, 4);
        Assert.Empty(_geocoder.Queries);
    }

    [Fact]
    public async Task Events_that_are_already_over_are_not_imported()
    {
        var client = ClientFor(Guid.NewGuid());
        _feed.Text = Calendar(
            Vevent("old", "Last month", DateTime.UtcNow.AddDays(-30), "Polna 40, Warszawa"),
            Vevent("new", "Tomorrow", Tomorrow10, "Polna 40, Warszawa"));

        var linked = await Link(client);

        Assert.Equal(1, linked.Report!.SkippedPast);
        Assert.Equal("Tomorrow", Assert.Single(await Events(client)).Title);
    }

    [Fact]
    public async Task A_recurring_event_is_imported_as_one_series_without_its_cancelled_dates()
    {
        var client = ClientFor(Guid.NewGuid());
        var first = Tomorrow10;
        _feed.Text = Calendar(Vevent("a", "Lecture", first, "Polna 40, Warszawa", 90,
            "RRULE:FREQ=DAILY;COUNT=4", $"EXDATE:{Stamp(first.AddDays(1))}"));

        var linked = await Link(client);

        Assert.Equal(1, linked.EventCount);   // one row for the whole series
        var days = (await Events(client)).Select(e => e.StartUtc.UtcDateTime).ToList();
        Assert.Equal([first, first.AddDays(2), first.AddDays(3)], days);
    }

    [Fact]
    public async Task A_moved_occurrence_shows_up_at_its_new_time_and_not_at_the_old_one()
    {
        var client = ClientFor(Guid.NewGuid());
        var first = Tomorrow10;
        _feed.Text = Calendar(
            Vevent("a", "Lecture", first, "Polna 40, Warszawa", 60, "RRULE:FREQ=DAILY;COUNT=3"),
            Vevent("a", "Lecture (moved)", first.AddDays(1).AddHours(4), "Polna 40, Warszawa", 60, $"RECURRENCE-ID:{Stamp(first.AddDays(1))}"));

        await Link(client);

        var events = await Events(client);
        Assert.Equal(["Lecture", "Lecture (moved)", "Lecture"], events.Select(e => e.Title));
        Assert.Equal(first.AddDays(1).AddHours(4), events[1].StartUtc.UtcDateTime);
        Assert.DoesNotContain(events, e => e.StartUtc.UtcDateTime == first.AddDays(1));
    }

    // --- keeping in sync ---

    [Fact]
    public async Task Syncing_again_updates_events_instead_of_duplicating_them()
    {
        var client = ClientFor(Guid.NewGuid());
        _feed.Text = Calendar(Vevent("a", "Lesson", Tomorrow10, "Polna 40, Warszawa"));
        var linked = await Link(client);
        var id = Assert.Single(await Events(client)).Id;

        var again = await Resync(client, linked.Id);
        Assert.Equal(0, again.Report!.Created + again.Report.Updated + again.Report.Removed);

        _feed.Text = Calendar(Vevent("a", "Lesson (room 2)", Tomorrow10.AddHours(1), "Polna 40, Warszawa"));
        var changed = await Resync(client, linked.Id);

        Assert.Equal(1, changed.Report!.Updated);
        var evt = Assert.Single(await Events(client));
        Assert.Equal(id, evt.Id);   // the same event, edited
        Assert.Equal("Lesson (room 2)", evt.Title);
        Assert.Equal(new DateTimeOffset(Tomorrow10.AddHours(1), TimeSpan.Zero), evt.StartUtc);
    }

    [Fact]
    public async Task Events_that_left_the_feed_or_lost_their_location_are_removed()
    {
        var client = ClientFor(Guid.NewGuid());
        _feed.Text = Calendar(
            Vevent("a", "Stays", Tomorrow10, "Polna 40, Warszawa"),
            Vevent("b", "Deleted", Tomorrow10.AddHours(2), "Polna 40, Warszawa"),
            Vevent("c", "Loses location", Tomorrow10.AddHours(4), "Polna 40, Warszawa"));
        var linked = await Link(client);

        _feed.Text = Calendar(
            Vevent("a", "Stays", Tomorrow10, "Polna 40, Warszawa"),
            Vevent("c", "Loses location", Tomorrow10.AddHours(4), location: null));
        var report = (await Resync(client, linked.Id)).Report!;

        Assert.Equal(2, report.Removed);
        Assert.Equal("Stays", Assert.Single(await Events(client)).Title);
    }

    [Fact]
    public async Task A_failing_download_keeps_the_schedule_and_records_the_error()
    {
        var client = ClientFor(Guid.NewGuid());
        _feed.Text = Calendar(Vevent("a", "Lesson", Tomorrow10, "Polna 40, Warszawa"));
        var linked = await Link(client);

        _feed.Failure = new CalendarFetchException("The calendar server answered 503.");
        var response = await client.PostAsync($"/calendars/{linked.Id}/sync", null);

        Assert.Equal(HttpStatusCode.BadGateway, response.StatusCode);
        Assert.Single(await Events(client));
        var listed = Assert.Single((await client.GetFromJsonAsync<CalendarResponse[]>("/calendars"))!);
        Assert.Equal("The calendar server answered 503.", listed.LastError);
        Assert.Equal(1, listed.EventCount);
    }

    [Fact]
    public async Task A_feed_that_turns_into_a_web_page_does_not_wipe_the_schedule()
    {
        var client = ClientFor(Guid.NewGuid());
        _feed.Text = Calendar(Vevent("a", "Lesson", Tomorrow10, "Polna 40, Warszawa"));
        var linked = await Link(client);

        _feed.Text = "<html><body>Please sign in</body></html>";
        var response = await client.PostAsync($"/calendars/{linked.Id}/sync", null);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Single(await Events(client));
    }

    [Fact]
    public async Task A_geocoder_outage_does_not_remove_events_that_are_already_imported()
    {
        var client = ClientFor(Guid.NewGuid());
        _feed.Text = Calendar(Vevent("a", "Lesson", Tomorrow10, "Polna 40, Warszawa"));
        var linked = await Link(client);

        // A new, unknown location arrives while the geocoder is down; the known event must survive the sync.
        _geocoder.Fail = true;
        _feed.Text = Calendar(
            Vevent("a", "Lesson", Tomorrow10, "Polna 40, Warszawa"),
            Vevent("b", "New", Tomorrow10.AddHours(2), "Brand New Street 1, Warszawa"));
        var report = (await Resync(client, linked.Id)).Report!;

        Assert.Equal(0, report.Removed);
        Assert.Equal(["Brand New Street 1, Warszawa"], report.Unresolved);
        Assert.Equal("Lesson", Assert.Single(await Events(client)).Title);
    }

    // --- linking rules ---

    [Fact]
    public async Task A_link_that_does_not_work_is_not_kept()
    {
        var client = ClientFor(Guid.NewGuid());
        _feed.Text = "this is not a calendar";

        var response = await client.PostAsJsonAsync("/calendars", new LinkCalendarRequest("Broken", FeedUrl));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Empty((await client.GetFromJsonAsync<CalendarResponse[]>("/calendars"))!);
    }

    [Theory]
    [InlineData("http://calendar.example.com/a.ics")]
    [InlineData("https://localhost/a.ics")]
    [InlineData("https://192.168.0.5/a.ics")]
    [InlineData("")]
    public async Task Addresses_the_server_must_not_fetch_are_refused_before_any_download(string url)
    {
        var client = ClientFor(Guid.NewGuid());

        var response = await client.PostAsJsonAsync("/calendars", new LinkCalendarRequest("Bad", url));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(0, _feed.Fetches);
    }

    [Fact]
    public async Task The_secret_address_never_comes_back_from_the_api()
    {
        var client = ClientFor(Guid.NewGuid());
        _feed.Text = Calendar(Vevent("a", "Lesson", Tomorrow10, "Polna 40, Warszawa"));

        var created = await client.PostAsJsonAsync("/calendars", new LinkCalendarRequest("School", FeedUrl));
        var listed = await client.GetStringAsync("/calendars");

        Assert.DoesNotContain(Secret, await created.Content.ReadAsStringAsync());
        Assert.DoesNotContain(Secret, listed);
        Assert.Contains("calendar.example.com", listed);
    }

    [Fact]
    public async Task Unlinking_removes_the_imported_events_but_not_manual_ones()
    {
        var client = ClientFor(Guid.NewGuid());
        var place = await (await client.PostAsJsonAsync("/places", new AddPlaceRequest("Gym", 52.2, 21.0, null))).Content.ReadFromJsonAsync<PlaceResponse>();
        var start = new DateTimeOffset(Tomorrow10.AddHours(5), TimeSpan.Zero);
        await client.PostAsJsonAsync("/events", new LateNot.Schedule.Features.AddEvent.AddEventRequest("Workout", place!.Id, start, start.AddHours(1), "Europe/Warsaw"));
        _feed.Text = Calendar(Vevent("a", "Lesson", Tomorrow10, "Polna 40, Warszawa"));
        var linked = await Link(client);

        var response = await client.DeleteAsync($"/calendars/{linked.Id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal("Workout", Assert.Single(await Events(client)).Title);
        Assert.Empty((await client.GetFromJsonAsync<CalendarResponse[]>("/calendars"))!);
    }

    [Fact]
    public async Task Unlinking_can_keep_the_events_as_ordinary_ones()
    {
        var client = ClientFor(Guid.NewGuid());
        _feed.Text = Calendar(Vevent("a", "Lesson", Tomorrow10, "Polna 40, Warszawa"));
        var linked = await Link(client);

        await client.DeleteAsync($"/calendars/{linked.Id}?keepEvents=true");

        var evt = Assert.Single(await Events(client));
        Assert.Null(evt.SourceId);
    }

    [Fact]
    public async Task Calendars_belong_to_their_owner()
    {
        var alice = ClientFor(Guid.NewGuid());
        var bob = ClientFor(Guid.NewGuid());
        _feed.Text = Calendar(Vevent("a", "Lesson", Tomorrow10, "Polna 40, Warszawa"));
        var linked = await Link(alice);

        Assert.Empty((await bob.GetFromJsonAsync<CalendarResponse[]>("/calendars"))!);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.PostAsync($"/calendars/{linked.Id}/sync", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await bob.DeleteAsync($"/calendars/{linked.Id}")).StatusCode);
        Assert.Empty(await Events(bob));
    }

    [Fact]
    public async Task A_sync_does_a_limited_number_of_lookups_and_the_next_one_carries_on()
    {
        var limited = _factory.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
            s.Configure<CalendarSyncOptions>(o => o.MaxNewLookupsPerRun = 1)));
        var client = ClientFor(Guid.NewGuid(), limited);
        _feed.Text = Calendar(
            Vevent("a", "First", Tomorrow10, "Twarda 18, 00-105 Warszawa"),
            Vevent("b", "Second", Tomorrow10.AddHours(2), "Polna 40, Warszawa"));

        var linked = await Link(client);

        Assert.Equal(1, linked.Report!.Created);
        Assert.Equal(1, linked.PendingLocations);
        Assert.Equal("First", Assert.Single(await Events(client)).Title);

        var next = await Resync(client, linked.Id);

        Assert.Equal(1, next.Report!.Created);
        Assert.Equal(0, next.PendingLocations);
        Assert.Equal(2, (await Events(client)).Length);
    }

    // --- the background worker ---

    [Fact]
    public async Task The_worker_syncs_calendars_that_are_due_and_leaves_fresh_ones_alone()
    {
        var user = Guid.NewGuid();
        var client = ClientFor(user);
        _feed.Text = Calendar(Vevent("a", "Lesson", Tomorrow10, "Polna 40, Warszawa"));
        await Link(client);
        _feed.Text = Calendar(Vevent("a", "Lesson (changed)", Tomorrow10, "Polna 40, Warszawa"));

        await RunWorkerAsync(user, SystemClock.Instance.GetCurrentInstant());
        Assert.Equal("Lesson", Assert.Single(await Events(client)).Title);   // synced a moment ago: not due yet

        await RunWorkerAsync(user, SystemClock.Instance.GetCurrentInstant() + Duration.FromMinutes(31));
        Assert.Equal("Lesson (changed)", Assert.Single(await Events(client)).Title);
    }

    [Fact]
    public async Task The_worker_does_not_stop_when_one_calendar_fails()
    {
        var user = Guid.NewGuid();
        var client = ClientFor(user);
        _feed.Text = Calendar(Vevent("a", "Lesson", Tomorrow10, "Polna 40, Warszawa"));
        await Link(client);

        _feed.Failure = new CalendarFetchException("The calendar server could not be reached.");
        await RunWorkerAsync(user, SystemClock.Instance.GetCurrentInstant() + Duration.FromMinutes(31));   // must not throw

        var listed = Assert.Single((await client.GetFromJsonAsync<CalendarResponse[]>("/calendars"))!);
        Assert.Equal("The calendar server could not be reached.", listed.LastError);
        Assert.Single(await Events(client));
    }

    private async Task RunWorkerAsync(Guid user, Instant now)
    {
        AmbientUser.Current.Value = user;
        try
        {
            await using var scope = _factory.Services.CreateAsyncScope();
            var sp = scope.ServiceProvider;
            var worker = new CalendarSyncWorker(
                sp.GetRequiredService<IServiceScopeFactory>(), new FixedClock(now),
                sp.GetRequiredService<IOptions<CalendarSyncOptions>>(), NullLogger<CalendarSyncWorker>.Instance);
            await worker.RunDueAsync(sp, CancellationToken.None);
        }
        finally
        {
            AmbientUser.Current.Value = null;
        }
    }

    // --- fakes ---

    private sealed class FakeFeed : ICalendarFetcher
    {
        public string Text { get; set; } = "";
        public Exception? Failure { get; set; }
        public int Fetches { get; private set; }

        public Task<string> FetchAsync(Uri url, CancellationToken ct = default)
        {
            Fetches++;
            return Failure is null ? Task.FromResult(Text) : Task.FromException<string>(Failure);
        }
    }

    private sealed class FakeGeocoder : IGeocoder
    {
        public Dictionary<string, (double Lat, double Lon)> Known { get; } = new(StringComparer.OrdinalIgnoreCase);
        public List<string> Queries { get; } = [];
        public bool Fail { get; set; }

        public Task<GeocodeResult?> GeocodeAsync(string query, CancellationToken ct = default)
        {
            Queries.Add(query);
            if (Fail) throw new GeocodingException("down");
            return Task.FromResult(Known.TryGetValue(query, out var hit) ? new GeocodeResult(hit.Lat, hit.Lon) : null);
        }
    }

    private sealed class FixedClock(Instant now) : IClock
    {
        public Instant GetCurrentInstant() => now;
    }
}
