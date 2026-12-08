using System.Net;
using System.Net.Http.Json;
using LateNot.Schedule.Features;
using LateNot.Schedule.Features.AddEvent;
using LateNot.Schedule.Features.AddPlace;

namespace LateNot.Integration.Tests;

public class RecurringEventsApiTests(LateNotApiFactory factory) : IClassFixture<LateNotApiFactory>
{
    // Monday 2026-10-19 08:00 in Warsaw (CEST, UTC+2); the clocks go back on Sunday 2026-10-25.
    private static readonly DateTimeOffset FirstMonday = new(2026, 10, 19, 6, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task A_weekly_series_is_listed_as_one_entry_per_occurrence_in_the_range()
    {
        var client = factory.CreateClientFor(Guid.NewGuid());
        var place = await CreatePlace(client);
        await CreateSeries(client, place, "FREQ=WEEKLY;BYDAY=MO,WE");

        var events = await List(client, FirstMonday.AddDays(-1), FirstMonday.AddDays(15));

        Assert.Equal(5, events.Length); // Mon 19, Wed 21, Mon 26, Wed 28, Mon Nov 2
        Assert.All(events, e => Assert.Equal("Lecture", e.Title));
        Assert.All(events, e => Assert.Equal("FREQ=WEEKLY;BYDAY=MO,WE", e.RecurrenceRule));
    }

    [Fact]
    public async Task Occurrences_keep_their_local_time_across_the_autumn_clock_change()
    {
        var client = factory.CreateClientFor(Guid.NewGuid());
        var place = await CreatePlace(client);
        await CreateSeries(client, place, "FREQ=WEEKLY");

        var events = await List(client, FirstMonday.AddDays(-1), FirstMonday.AddDays(9));

        Assert.Equal(new DateTimeOffset(2026, 10, 19, 6, 0, 0, TimeSpan.Zero), events[0].StartUtc); // 08:00 CEST
        Assert.Equal(new DateTimeOffset(2026, 10, 26, 7, 0, 0, TimeSpan.Zero), events[1].StartUtc);  // 08:00 CET
    }

    [Fact]
    public async Task A_series_that_started_before_the_range_is_still_found()
    {
        var client = factory.CreateClientFor(Guid.NewGuid());
        var place = await CreatePlace(client);
        await CreateSeries(client, place, "FREQ=DAILY");

        var events = await List(client, FirstMonday.AddDays(40), FirstMonday.AddDays(42));

        Assert.Equal(2, events.Length);
    }

    [Fact]
    public async Task A_series_that_has_ended_is_not_listed_afterwards()
    {
        var client = factory.CreateClientFor(Guid.NewGuid());
        var place = await CreatePlace(client);
        await CreateSeries(client, place, "FREQ=DAILY;COUNT=3");

        Assert.Empty(await List(client, FirstMonday.AddDays(10), FirstMonday.AddDays(20)));
    }

    [Fact]
    public async Task An_occurrence_that_started_before_the_range_but_is_still_running_is_listed()
    {
        var client = factory.CreateClientFor(Guid.NewGuid());
        var place = await CreatePlace(client);
        await CreateSeries(client, place, "FREQ=DAILY"); // 08:00-09:30 Warsaw

        var events = await List(client, FirstMonday.AddDays(3).AddMinutes(30), FirstMonday.AddDays(3).AddMinutes(45));

        Assert.Single(events);
    }

    [Fact]
    public async Task A_series_and_a_one_off_event_are_sorted_together()
    {
        var client = factory.CreateClientFor(Guid.NewGuid());
        var place = await CreatePlace(client);
        await CreateSeries(client, place, "FREQ=DAILY");
        await client.PostAsJsonAsync("/events", new AddEventRequest("Dentist", place.Id, FirstMonday.AddHours(10), FirstMonday.AddHours(11), "Europe/Warsaw"));

        var events = await List(client, FirstMonday.AddHours(-1), FirstMonday.AddDays(1));

        Assert.Equal(["Lecture", "Dentist"], events.Select(e => e.Title));
        Assert.Null(events[1].RecurrenceRule);
    }

    [Fact]
    public async Task An_RRULE_prefix_is_accepted_and_stripped()
    {
        var client = factory.CreateClientFor(Guid.NewGuid());
        var place = await CreatePlace(client);

        var response = await CreateSeries(client, place, "RRULE:FREQ=DAILY;COUNT=2");

        Assert.Equal("FREQ=DAILY;COUNT=2", (await response.Content.ReadFromJsonAsync<EventResponse>())!.RecurrenceRule);
    }

    [Theory]
    [InlineData("every monday")]
    [InlineData("FREQ=HOURLY")]
    public async Task An_invalid_rule_is_a_validation_error(string rule)
    {
        var client = factory.CreateClientFor(Guid.NewGuid());
        var place = await CreatePlace(client);

        var response = await CreateSeries(client, place, rule);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static async Task<HttpResponseMessage> CreateSeries(HttpClient client, PlaceResponse place, string rule) =>
        await client.PostAsJsonAsync("/events", new AddEventRequest(
            "Lecture", place.Id, FirstMonday, FirstMonday.AddMinutes(90), "Europe/Warsaw", RecurrenceRule: rule));

    private static async Task<PlaceResponse> CreatePlace(HttpClient client)
    {
        var response = await client.PostAsJsonAsync("/places", new AddPlaceRequest("Uni", 52.22, 21.01, null));
        return (await response.Content.ReadFromJsonAsync<PlaceResponse>())!;
    }

    private static async Task<EventResponse[]> List(HttpClient client, DateTimeOffset from, DateTimeOffset to) =>
        (await client.GetFromJsonAsync<EventResponse[]>($"/events?from={from.UtcDateTime:O}&to={to.UtcDateTime:O}"))!;
}
