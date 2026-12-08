using System.Net;
using System.Net.Http.Json;
using LateNot.Schedule.Domain;
using LateNot.Schedule.Features;
using LateNot.Schedule.Features.AddEvent;
using LateNot.Schedule.Features.AddPlace;
using LateNot.Schedule.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using NodaTime;

namespace LateNot.Integration.Tests;

/// <summary>Reading, changing, deleting and skipping events, through the real API and database.</summary>
public class EditEventsApiTests(LateNotApiFactory factory) : IClassFixture<LateNotApiFactory>
{
    // Monday 2026-10-19 08:00 in Warsaw (CEST, UTC+2); the clocks go back on Sunday 2026-10-25.
    private static readonly DateTimeOffset FirstMonday = new(2026, 10, 19, 6, 0, 0, TimeSpan.Zero);

    // The next Monday, 08:00 again but in winter time (UTC+1), so one hour later in UTC.
    private static readonly DateTimeOffset SecondMonday = new(2026, 10, 26, 7, 0, 0, TimeSpan.Zero);

    private HttpClient NewUser() => factory.CreateClientFor(Guid.NewGuid());

    private static async Task<PlaceResponse> CreatePlace(HttpClient client, string name = "PJATK")
    {
        var response = await client.PostAsJsonAsync("/places", new AddPlaceRequest(name, 52.22, 21.01, null));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PlaceResponse>())!;
    }

    private static AddEventRequest Request(Guid placeId, string title = "Lecture", DateTimeOffset? start = null, int minutes = 90,
        string? rule = null, int arriveEarly = 10, string? notes = null)
    {
        var s = start ?? FirstMonday;
        return new AddEventRequest(title, placeId, s, s.AddMinutes(minutes), "Europe/Warsaw", arriveEarly, notes, rule);
    }

    private static async Task<EventResponse> Create(HttpClient client, AddEventRequest request)
    {
        var response = await client.PostAsJsonAsync("/events", request);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<EventResponse>())!;
    }

    private static async Task<EventResponse[]> List(HttpClient client, DateTimeOffset from, DateTimeOffset to) =>
        (await client.GetFromJsonAsync<EventResponse[]>($"/events?from={Uri.EscapeDataString(from.ToString("o"))}&to={Uri.EscapeDataString(to.ToString("o"))}"))!;

    private static Task<EventResponse[]> Month(HttpClient client) => List(client, FirstMonday.AddDays(-1), FirstMonday.AddDays(40));

    /// <summary>The UTC form of an occurrence's start, safe in a URL path.</summary>
    private static string Path(Guid id, DateTimeOffset occurrence) =>
        $"/events/{id}/occurrences/{Uri.EscapeDataString(occurrence.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'"))}";

    // ---- reading

    [Fact]
    public async Task An_event_can_be_read_with_all_its_details()
    {
        var client = NewUser();
        var place = await CreatePlace(client, "Home");
        var created = await Create(client, Request(place.Id, "Gym", rule: "FREQ=WEEKLY", arriveEarly: 5, notes: "bring towel"));

        var evt = (await client.GetFromJsonAsync<EventResponse>($"/events/{created.Id}"))!;

        Assert.Equal(("Gym", "Home", "FREQ=WEEKLY", 5, "bring towel"), (evt.Title, evt.PlaceName, evt.RecurrenceRule, evt.ArriveEarlyMinutes, evt.Notes));
        Assert.Equal(FirstMonday, evt.StartUtc);
    }

    [Fact]
    public async Task An_unknown_event_and_another_users_event_are_not_found()
    {
        var owner = NewUser();
        var created = await Create(owner, Request((await CreatePlace(owner)).Id));

        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/events/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await NewUser().GetAsync($"/events/{created.Id}")).StatusCode);
    }

    // ---- changing the event itself

    [Fact]
    public async Task A_one_off_event_can_be_changed()
    {
        var client = NewUser();
        var place = await CreatePlace(client);
        var created = await Create(client, Request(place.Id));
        var newStart = FirstMonday.AddDays(2).AddHours(3);

        var response = await client.PutAsJsonAsync($"/events/{created.Id}", Request(place.Id, "Seminar", newStart, 60, arriveEarly: 20, notes: "room 3"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var updated = (await response.Content.ReadFromJsonAsync<EventResponse>())!;
        Assert.Equal(("Seminar", 20, "room 3"), (updated.Title, updated.ArriveEarlyMinutes, updated.Notes));

        var listed = Assert.Single(await Month(client));
        Assert.Equal(newStart, listed.StartUtc);
        Assert.Equal(newStart.AddMinutes(60), listed.EndUtc);
    }

    [Fact]
    public async Task Changing_the_place_is_saved()
    {
        var client = NewUser();
        var first = await CreatePlace(client, "Home");
        var second = await CreatePlace(client, "Office");
        var created = await Create(client, Request(first.Id));

        var response = await client.PutAsJsonAsync($"/events/{created.Id}", Request(second.Id));

        Assert.Equal("Office", (await response.Content.ReadFromJsonAsync<EventResponse>())!.PlaceName);
        var reread = (await client.GetFromJsonAsync<EventResponse>($"/events/{created.Id}"))!;
        Assert.Equal((second.Id, "Office"), (reread.PlaceId, reread.PlaceName));
    }

    [Fact]
    public async Task A_series_can_be_made_to_repeat_differently_or_not_at_all()
    {
        var client = NewUser();
        var place = await CreatePlace(client);
        var created = await Create(client, Request(place.Id, rule: "FREQ=WEEKLY"));

        await client.PutAsJsonAsync($"/events/{created.Id}", Request(place.Id, rule: "FREQ=WEEKLY;INTERVAL=2"));
        Assert.Equal(3, (await Month(client)).Length); // 19 Oct, 2 Nov, 16 Nov, 30 Nov (the window ends before 30 Nov)

        await client.PutAsJsonAsync($"/events/{created.Id}", Request(place.Id, rule: null));
        Assert.Single(await Month(client));
    }

    [Fact]
    public async Task Moving_a_whole_series_to_another_time_keeps_its_skipped_dates_skipped()
    {
        var client = NewUser();
        var place = await CreatePlace(client);
        var created = await Create(client, Request(place.Id, rule: "FREQ=WEEKLY"));
        await client.DeleteAsync(Path(created.Id, SecondMonday)); // skip 26 Oct 08:00 CET

        await client.PutAsJsonAsync($"/events/{created.Id}", Request(place.Id, start: FirstMonday.AddHours(2), rule: "FREQ=WEEKLY"));

        var days = (await Month(client)).Select(e => e.StartUtc.UtcDateTime.Date).ToList();
        Assert.DoesNotContain(new DateTime(2026, 10, 26), days);
        Assert.Contains(new DateTime(2026, 10, 19), days);
        Assert.Contains(new DateTime(2026, 11, 2), days);
    }

    [Fact]
    public async Task A_change_that_is_not_valid_is_refused_and_leaves_the_event_alone()
    {
        var client = NewUser();
        var place = await CreatePlace(client);
        var created = await Create(client, Request(place.Id, "Keep me"));

        var blank = await client.PutAsJsonAsync($"/events/{created.Id}", Request(place.Id, title: " "));
        var backwards = await client.PutAsJsonAsync($"/events/{created.Id}", Request(place.Id) with { End = FirstMonday.AddMinutes(-5) });
        var badRule = await client.PutAsJsonAsync($"/events/{created.Id}", Request(place.Id, rule: "FREQ=HOURLY"));

        Assert.All([blank, backwards, badRule], r => Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode));
        Assert.Equal("Keep me", (await client.GetFromJsonAsync<EventResponse>($"/events/{created.Id}"))!.Title);
    }

    [Fact]
    public async Task Changing_to_an_unknown_place_or_changing_an_unknown_or_foreign_event_is_not_found()
    {
        var owner = NewUser();
        var place = await CreatePlace(owner);
        var created = await Create(owner, Request(place.Id));

        Assert.Equal(HttpStatusCode.NotFound, (await owner.PutAsJsonAsync($"/events/{created.Id}", Request(Guid.NewGuid()))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.PutAsJsonAsync($"/events/{Guid.NewGuid()}", Request(place.Id))).StatusCode);

        var stranger = NewUser();
        var theirPlace = await CreatePlace(stranger);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PutAsJsonAsync($"/events/{created.Id}", Request(theirPlace.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.PutAsJsonAsync($"/events/{created.Id}", Request(theirPlace.Id))).StatusCode); // someone else's place
    }

    // ---- deleting

    [Fact]
    public async Task Deleting_an_event_removes_all_of_it()
    {
        var client = NewUser();
        var created = await Create(client, Request((await CreatePlace(client)).Id, rule: "FREQ=WEEKLY"));

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync($"/events/{created.Id}")).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/events/{created.Id}")).StatusCode);
        Assert.Empty(await Month(client));
    }

    [Fact]
    public async Task Deleting_an_unknown_or_foreign_event_is_not_found_and_changes_nothing()
    {
        var owner = NewUser();
        var created = await Create(owner, Request((await CreatePlace(owner)).Id));

        Assert.Equal(HttpStatusCode.NotFound, (await owner.DeleteAsync($"/events/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await NewUser().DeleteAsync($"/events/{created.Id}")).StatusCode);
        Assert.Single(await Month(owner));
    }

    // ---- just this one: skipping

    [Fact]
    public async Task Skipping_one_date_leaves_the_rest_of_the_series()
    {
        var client = NewUser();
        var created = await Create(client, Request((await CreatePlace(client)).Id, rule: "FREQ=WEEKLY"));

        var response = await client.DeleteAsync(Path(created.Id, SecondMonday));

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        var days = (await List(client, FirstMonday.AddDays(-1), FirstMonday.AddDays(22))).Select(e => e.StartUtc.UtcDateTime.Date).ToList();
        Assert.Equal([new DateTime(2026, 10, 19), new DateTime(2026, 11, 2), new DateTime(2026, 11, 9)], days);
    }

    [Fact]
    public async Task Skipping_a_date_twice_is_harmless()
    {
        var client = NewUser();
        var created = await Create(client, Request((await CreatePlace(client)).Id, rule: "FREQ=WEEKLY"));
        var path = Path(created.Id, SecondMonday);

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(path)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(path)).StatusCode);
    }

    [Fact]
    public async Task Skipping_a_time_that_is_not_an_occurrence_is_not_found()
    {
        var client = NewUser();
        var created = await Create(client, Request((await CreatePlace(client)).Id, rule: "FREQ=WEEKLY"));

        var response = await client.DeleteAsync(Path(created.Id, FirstMonday.AddDays(8)));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(4, (await List(client, FirstMonday.AddDays(-1), FirstMonday.AddDays(25))).Length);
    }

    [Fact]
    public async Task Skipping_the_only_occurrence_of_a_one_off_event_deletes_it()
    {
        var client = NewUser();
        var created = await Create(client, Request((await CreatePlace(client)).Id));

        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync(Path(created.Id, FirstMonday.AddHours(1)))).StatusCode); // not its start
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync(Path(created.Id, FirstMonday))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"/events/{created.Id}")).StatusCode);
    }

    // ---- just this one: changing

    [Fact]
    public async Task Changing_just_one_date_skips_it_and_adds_a_one_off_in_its_place()
    {
        var client = NewUser();
        var place = await CreatePlace(client);
        var created = await Create(client, Request(place.Id, rule: "FREQ=WEEKLY"));
        var moved = SecondMonday.AddHours(3); // that Monday, three hours later

        var response = await client.PutAsJsonAsync(Path(created.Id, SecondMonday), Request(place.Id, "Lecture (moved)", moved, 60));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var replacement = (await response.Content.ReadFromJsonAsync<EventResponse>())!;
        Assert.NotEqual(created.Id, replacement.Id);
        Assert.Null(replacement.RecurrenceRule);

        var listed = await List(client, FirstMonday.AddDays(-1), FirstMonday.AddDays(15));
        Assert.Equal(3, listed.Length);
        Assert.Equal(["Lecture", "Lecture (moved)", "Lecture"], listed.Select(e => e.Title));
        Assert.Equal(moved, listed[1].StartUtc);
        Assert.Equal(created.Id, listed[0].Id);                 // the series is still there for the other dates
        Assert.Equal(replacement.Id, listed[1].Id);
    }

    [Fact]
    public async Task A_single_date_cannot_be_made_to_repeat()
    {
        var client = NewUser();
        var place = await CreatePlace(client);
        var created = await Create(client, Request(place.Id, rule: "FREQ=WEEKLY"));

        var response = await client.PutAsJsonAsync(Path(created.Id, FirstMonday), Request(place.Id, rule: "FREQ=DAILY"));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(4, (await List(client, FirstMonday.AddDays(-1), FirstMonday.AddDays(25))).Length); // nothing was skipped or added
    }

    [Fact]
    public async Task Changing_just_one_date_of_an_event_that_does_not_repeat_is_refused()
    {
        var client = NewUser();
        var place = await CreatePlace(client);
        var created = await Create(client, Request(place.Id));

        var response = await client.PutAsJsonAsync(Path(created.Id, FirstMonday), Request(place.Id));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Changing_just_one_date_needs_a_real_occurrence_and_a_known_place()
    {
        var client = NewUser();
        var place = await CreatePlace(client);
        var created = await Create(client, Request(place.Id, rule: "FREQ=WEEKLY"));

        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync(Path(created.Id, FirstMonday.AddDays(3)), Request(place.Id))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PutAsJsonAsync(Path(created.Id, FirstMonday), Request(Guid.NewGuid()))).StatusCode);
        Assert.Equal(4, (await List(client, FirstMonday.AddDays(-1), FirstMonday.AddDays(25))).Length);
    }

    // ---- imported events are read-only here

    [Fact]
    public async Task An_event_imported_from_a_calendar_cannot_be_changed_deleted_or_skipped()
    {
        var user = Guid.NewGuid();
        var client = factory.CreateClientFor(user);
        var place = await CreatePlace(client);
        var importedId = Guid.Empty;
        await factory.RunAsUserAsync(user, async sp =>
        {
            var db = sp.GetRequiredService<ScheduleDbContext>();
            var start = Instant.FromDateTimeOffset(FirstMonday);
            var imported = Event.Import(Guid.NewGuid(), "uid-1", "School", place.Id, start, start + Duration.FromHours(1), "Europe/Warsaw", "FREQ=WEEKLY", []);
            db.Events.Add(imported);
            await db.SaveChangesAsync();
            importedId = imported.Id;
        });

        var update = await client.PutAsJsonAsync($"/events/{importedId}", Request(place.Id, "Changed"));
        var delete = await client.DeleteAsync($"/events/{importedId}");
        var skip = await client.DeleteAsync(Path(importedId, SecondMonday));
        var edit = await client.PutAsJsonAsync(Path(importedId, SecondMonday), Request(place.Id, "Moved"));

        Assert.All([update, delete, skip, edit], r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));
        Assert.Contains("linked calendar", await update.Content.ReadAsStringAsync());
        Assert.Equal("School", (await client.GetFromJsonAsync<EventResponse>($"/events/{importedId}"))!.Title);
    }
}
