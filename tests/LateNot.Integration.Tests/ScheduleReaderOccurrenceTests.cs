using System.Net.Http.Json;
using LateNot.Schedule.Contracts;
using LateNot.Schedule.Features;
using LateNot.Schedule.Features.AddEvent;
using LateNot.Schedule.Features.AddPlace;
using Microsoft.Extensions.DependencyInjection;
using NodaTime;

namespace LateNot.Integration.Tests;

/// <summary>What other modules see: <see cref="IScheduleReader"/> speaks in occurrences.</summary>
public class ScheduleReaderOccurrenceTests(LateNotApiFactory factory) : IClassFixture<LateNotApiFactory>
{
    // Monday 2026-11-23 08:00 in Warsaw (CET).
    private static readonly DateTimeOffset FirstMonday = new(2026, 11, 23, 7, 0, 0, TimeSpan.Zero);

    private async Task<(Guid UserId, Guid EventId)> SeedWeeklyAsync()
    {
        var user = Guid.NewGuid();
        var client = factory.CreateClientFor(user);
        var place = await (await client.PostAsJsonAsync("/places", new AddPlaceRequest("Uni", 52.22, 21.01, null)))
            .Content.ReadFromJsonAsync<PlaceResponse>();
        var evt = await (await client.PostAsJsonAsync("/events", new AddEventRequest(
                "Lecture", place!.Id, FirstMonday, FirstMonday.AddMinutes(90), "Europe/Warsaw", RecurrenceRule: "FREQ=WEEKLY;BYDAY=MO")))
            .Content.ReadFromJsonAsync<EventResponse>();
        return (user, evt!.Id);
    }

    [Fact]
    public async Task Events_starting_between_returns_one_entry_per_occurrence_with_that_occurrences_start()
    {
        var (user, eventId) = await SeedWeeklyAsync();
        var from = Instant.FromDateTimeOffset(FirstMonday).Minus(Duration.FromDays(1));

        await factory.RunAsUserAsync(user, async sp =>
        {
            var found = await sp.GetRequiredService<IScheduleReader>().GetEventsStartingBetweenAsync(from, from + Duration.FromDays(16));

            Assert.Equal(3, found.Count);
            Assert.All(found, e => Assert.Equal(eventId, e.Id));
            Assert.Equal(
                [Instant.FromUtc(2026, 11, 23, 7, 0), Instant.FromUtc(2026, 11, 30, 7, 0), Instant.FromUtc(2026, 12, 7, 7, 0)],
                found.Select(e => e.StartUtc));
        });
    }

    [Fact]
    public async Task A_specific_occurrence_can_be_fetched_and_a_made_up_start_is_refused()
    {
        var (user, eventId) = await SeedWeeklyAsync();

        await factory.RunAsUserAsync(user, async sp =>
        {
            var reader = sp.GetRequiredService<IScheduleReader>();
            var second = Instant.FromUtc(2026, 11, 30, 7, 0);

            Assert.Equal(second, (await reader.GetEventAsync(eventId, second))!.StartUtc);
            Assert.Null(await reader.GetEventAsync(eventId, second + Duration.FromMinutes(1)));   // not an occurrence
            Assert.Null(await reader.GetEventAsync(eventId, second + Duration.FromDays(1)));      // a Tuesday
        });
    }

    [Fact]
    public async Task Without_an_occurrence_a_recurring_event_resolves_to_the_next_one_that_has_not_ended()
    {
        var (user, eventId) = await SeedWeeklyAsync();

        await factory.RunAsUserAsync(user, async sp =>
        {
            var found = await sp.GetRequiredService<IScheduleReader>().GetEventAsync(eventId);

            // The series began in the past, so "next" is a later Monday, 08:00 Warsaw time.
            Assert.NotNull(found);
            Assert.True(found.StartUtc > Instant.FromDateTimeOffset(FirstMonday));
            Assert.Equal(IsoDayOfWeek.Monday, found.StartUtc.InZone(DateTimeZoneProviders.Tzdb["Europe/Warsaw"]).DayOfWeek);
            Assert.Equal(new LocalTime(8, 0), found.StartUtc.InZone(DateTimeZoneProviders.Tzdb["Europe/Warsaw"]).TimeOfDay);
        });
    }
}

/// <summary>Which event the user comes from, as the planner needs to know it.</summary>
public class PrecedingEventTests(LateNotApiFactory factory) : IClassFixture<LateNotApiFactory>
{
    private static readonly DateTimeOffset Mon9 = new(2026, 11, 23, 8, 0, 0, TimeSpan.Zero); // 09:00 Warsaw

    private static async Task<PlaceResponse> Place(HttpClient c, string name) =>
        (await (await c.PostAsJsonAsync("/places", new AddPlaceRequest(name, 52.2, 21.0, null))).Content.ReadFromJsonAsync<PlaceResponse>())!;

    private static Task Event(HttpClient c, PlaceResponse place, string title, DateTimeOffset start, int minutes, string? rule = null) =>
        c.PostAsJsonAsync("/events", new AddEventRequest(title, place.Id, start, start.AddMinutes(minutes), "Europe/Warsaw", RecurrenceRule: rule));

    [Fact]
    public async Task Finds_the_event_that_ended_most_recently_within_the_window()
    {
        var user = Guid.NewGuid();
        var c = factory.CreateClientFor(user);
        var uni = await Place(c, "Uni");
        var gym = await Place(c, "Gym");
        await Event(c, uni, "Lecture", Mon9, 60);                       // 09:00-10:00
        await Event(c, gym, "Workout", Mon9.AddMinutes(70), 30);        // 10:10-10:40

        await factory.RunAsUserAsync(user, async sp =>
        {
            var next = Instant.FromDateTimeOffset(Mon9.AddMinutes(60 + 90));   // 11:30

            var preceding = await sp.GetRequiredService<IScheduleReader>().GetPrecedingEventAsync(next, Duration.FromMinutes(60));

            Assert.Equal("Workout", preceding!.Title);
            Assert.Equal("Gym", preceding.Place.Name);
            Assert.Equal(Instant.FromDateTimeOffset(Mon9.AddMinutes(100)), preceding.EndUtc);
        });
    }

    [Fact]
    public async Task Ignores_events_that_ended_longer_ago_than_the_window()
    {
        var user = Guid.NewGuid();
        var c = factory.CreateClientFor(user);
        await Event(c, await Place(c, "Uni"), "Lecture", Mon9, 60);   // ends 10:00

        await factory.RunAsUserAsync(user, async sp =>
        {
            var next = Instant.FromDateTimeOffset(Mon9.AddMinutes(60 + 61));   // 61 min after it ended

            Assert.Null(await sp.GetRequiredService<IScheduleReader>().GetPrecedingEventAsync(next, Duration.FromMinutes(60)));
        });
    }

    [Fact]
    public async Task Ignores_an_event_that_is_still_running_when_the_next_one_starts()
    {
        var user = Guid.NewGuid();
        var c = factory.CreateClientFor(user);
        await Event(c, await Place(c, "Uni"), "Lecture", Mon9, 120);   // ends 11:00

        await factory.RunAsUserAsync(user, async sp =>
        {
            var next = Instant.FromDateTimeOffset(Mon9.AddMinutes(90));   // 10:30, mid-lecture

            Assert.Null(await sp.GetRequiredService<IScheduleReader>().GetPrecedingEventAsync(next, Duration.FromMinutes(60)));
        });
    }

    [Fact]
    public async Task Finds_the_right_occurrence_of_a_recurring_event()
    {
        var user = Guid.NewGuid();
        var c = factory.CreateClientFor(user);
        await Event(c, await Place(c, "Uni"), "Lecture", Mon9, 60, "FREQ=DAILY");   // 09:00-10:00 every day

        await factory.RunAsUserAsync(user, async sp =>
        {
            var wednesdayNoon = Instant.FromDateTimeOffset(Mon9.AddDays(2).AddMinutes(90));

            var preceding = await sp.GetRequiredService<IScheduleReader>().GetPrecedingEventAsync(wednesdayNoon, Duration.FromMinutes(120));

            Assert.Equal(Instant.FromDateTimeOffset(Mon9.AddDays(2)), preceding!.StartUtc);   // Wednesday's, not Monday's
        });
    }

    [Fact]
    public async Task Does_not_see_another_users_events()
    {
        var alice = Guid.NewGuid();
        var c = factory.CreateClientFor(alice);
        await Event(c, await Place(c, "Uni"), "Lecture", Mon9, 60);

        await factory.RunAsUserAsync(Guid.NewGuid(), async sp =>
        {
            var next = Instant.FromDateTimeOffset(Mon9.AddMinutes(90));

            Assert.Null(await sp.GetRequiredService<IScheduleReader>().GetPrecedingEventAsync(next, Duration.FromMinutes(60)));
        });
    }
}
