using System.Net.Http.Json;
using LateNot.Notifications.Domain;
using LateNot.Notifications.Features.Reminders;
using LateNot.Notifications.Features.Telegram;
using LateNot.Notifications.Infrastructure;
using LateNot.Planning.Contracts;
using LateNot.Schedule.Features;
using LateNot.Schedule.Features.AddEvent;
using LateNot.Schedule.Features.AddPlace;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using NodaTime;

namespace LateNot.Integration.Tests;

public class NotificationsTests : IClassFixture<LateNotApiFactory>
{
    private readonly LateNotApiFactory _baseFactory;
    private readonly WebApplicationFactory<Program> _factory;

    public NotificationsTests(LateNotApiFactory factory)
    {
        _baseFactory = factory;
        _factory = factory.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        {
            s.RemoveAll<ILeavePlanProvider>();
            s.AddScoped<ILeavePlanProvider, NoPlanProvider>();
        }));
    }

    private HttpClient ClientFor(Guid user)
    {
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add(LateNotApiFactory.UserHeader, user.ToString());
        return client;
    }

    private async Task<string> IssueCodeAsync(HttpClient client)
    {
        var response = await client.PostAsync("/notifications/telegram/link", null);
        response.EnsureSuccessStatusCode();
        var body = (await response.Content.ReadFromJsonAsync<LinkCodeResponse>())!;
        Assert.Equal($"/start {body.Code}", body.SendToBot);
        return body.Code;
    }

    private async Task<T> AsUser<T>(Guid user, Func<BotCommandHandler, Task<T>> action)
    {
        T result = default!;
        await _baseFactory.RunAsUserAsync(user, async _ =>
        {
            await using var scope = _factory.Services.CreateAsyncScope();
            AmbientUser.Current.Value = user;
            result = await action(scope.ServiceProvider.GetRequiredService<BotCommandHandler>());
        });
        return result;
    }

    [Fact]
    public async Task Start_with_the_issued_code_links_the_chat()
    {
        var user = Guid.NewGuid();
        var code = await IssueCodeAsync(ClientFor(user));

        var reply = await AsUser(user, h => h.HandleAsync(chatId: 4242, $"/start {code}"));

        Assert.StartsWith("Linked.", reply);
    }

    [Fact]
    public async Task Stranger_with_a_wrong_code_gets_no_reply_and_cannot_use_commands()
    {
        var user = Guid.NewGuid();
        await IssueCodeAsync(ClientFor(user));

        var wrong = await AsUser(user, h => h.HandleAsync(666, "/start WRONGCODE"));
        var command = await AsUser(user, h => h.HandleAsync(666, "/today"));

        Assert.Null(wrong);
        Assert.Null(command);
    }

    [Fact]
    public async Task Bot_ignores_everyone_when_nothing_was_ever_linked()
    {
        var reply = await AsUser(Guid.NewGuid(), h => h.HandleAsync(1, "/today"));

        Assert.Null(reply);
    }

    [Fact]
    public async Task After_linking_a_different_chat_is_still_ignored()
    {
        var user = Guid.NewGuid();
        var code = await IssueCodeAsync(ClientFor(user));
        await AsUser(user, h => h.HandleAsync(4242, $"/start {code}"));

        var intruder = await AsUser(user, h => h.HandleAsync(999, "/today"));
        var owner = await AsUser(user, h => h.HandleAsync(4242, "/today"));

        Assert.Null(intruder);
        Assert.Equal("Nothing left today.", owner);
    }

    [Fact]
    public async Task Next_lists_the_upcoming_event_with_the_planner_note_when_no_route_exists()
    {
        var user = Guid.NewGuid();
        var client = ClientFor(user);
        var place = await (await client.PostAsJsonAsync("/places", new AddPlaceRequest("PJATK", 52.22, 21.01, null)))
            .Content.ReadFromJsonAsync<PlaceResponse>();
        var start = DateTimeOffset.UtcNow.AddDays(2);
        await client.PostAsJsonAsync("/events", new AddEventRequest("Lecture", place!.Id, start, start.AddHours(1), "Europe/Warsaw"));
        var code = await IssueCodeAsync(client);
        await AsUser(user, h => h.HandleAsync(4242, $"/start {code}"));

        var reply = await AsUser(user, h => h.HandleAsync(4242, "/next"));

        Assert.Contains("Lecture\nat PJATK", reply);
        Assert.Contains("no route", reply);
    }

    [Fact]
    public async Task Options_for_an_event_without_a_route_explains_why()
    {
        var user = Guid.NewGuid();
        var client = ClientFor(user);
        var place = await (await client.PostAsJsonAsync("/places", new AddPlaceRequest("PJATK", 52.22, 21.01, null)))
            .Content.ReadFromJsonAsync<PlaceResponse>();
        var start = DateTimeOffset.UtcNow.AddDays(2);
        await client.PostAsJsonAsync("/events", new AddEventRequest("Lecture", place!.Id, start, start.AddHours(1), "Europe/Warsaw"));
        var code = await IssueCodeAsync(client);
        await AsUser(user, h => h.HandleAsync(4242, $"/start {code}"));

        var reply = await AsUser(user, h => h.HandleAsync(4242, "/options"));

        Assert.Equal("Lecture: no route (set a default origin, or no journey arrives in time).", reply);
    }

    [Fact]
    public async Task Options_are_not_shown_to_other_chats()
    {
        var user = Guid.NewGuid();
        var code = await IssueCodeAsync(ClientFor(user));
        await AsUser(user, h => h.HandleAsync(4242, $"/start {code}"));

        Assert.Null(await AsUser(user, h => h.HandleAsync(999, "/options")));
    }

    [Fact]
    public async Task Tomorrow_lists_only_tomorrows_events()
    {
        var user = Guid.NewGuid();
        var client = ClientFor(user);
        var warsaw = DateTimeZoneProviders.Tzdb["Europe/Warsaw"];
        var tomorrow = SystemClock.Instance.GetCurrentInstant().InZone(warsaw).Date.PlusDays(1);
        DateTimeOffset At(LocalDate day, int hour) => day.At(new LocalTime(hour, 0)).InZoneLeniently(warsaw).ToDateTimeOffset();

        var place = await (await client.PostAsJsonAsync("/places", new AddPlaceRequest("Lwiw Croissants", 52.22, 21.01, null)))
            .Content.ReadFromJsonAsync<PlaceResponse>();
        await client.PostAsJsonAsync("/events", new AddEventRequest("Work", place!.Id, At(tomorrow, 6), At(tomorrow, 14), "Europe/Warsaw"));
        await client.PostAsJsonAsync("/events", new AddEventRequest("Dentist", place.Id, At(tomorrow.PlusDays(1), 9), At(tomorrow.PlusDays(1), 10), "Europe/Warsaw"));
        var code = await IssueCodeAsync(client);
        await AsUser(user, h => h.HandleAsync(4242, $"/start {code}"));

        var reply = await AsUser(user, h => h.HandleAsync(4242, "/tomorrow"));

        Assert.Contains("06:00 Work\nat Lwiw Croissants", reply);
        Assert.DoesNotContain("Dentist", reply);
    }

    [Fact]
    public async Task Tomorrow_with_nothing_planned_says_so()
    {
        var user = Guid.NewGuid();
        var code = await IssueCodeAsync(ClientFor(user));
        await AsUser(user, h => h.HandleAsync(4242, $"/start {code}"));

        Assert.Equal("Nothing planned for tomorrow.", await AsUser(user, h => h.HandleAsync(4242, "/tomorrow")));
    }

    [Fact]
    public async Task Tomorrow_is_not_shown_to_other_chats()
    {
        var user = Guid.NewGuid();
        var code = await IssueCodeAsync(ClientFor(user));
        await AsUser(user, h => h.HandleAsync(4242, $"/start {code}"));

        Assert.Null(await AsUser(user, h => h.HandleAsync(999, "/tomorrow")));
    }

    [Fact]
    public async Task Unknown_command_from_the_linked_chat_lists_the_commands()
    {
        var user = Guid.NewGuid();
        var code = await IssueCodeAsync(ClientFor(user));
        await AsUser(user, h => h.HandleAsync(4242, $"/start {code}"));

        Assert.Equal("Commands: /today, /tomorrow, /next, /options, /alerts, /here", await AsUser(user, h => h.HandleAsync(4242, "/dance")));
    }

    [Fact]
    public async Task Notification_log_refuses_a_second_entry_for_the_same_event_and_stage()
    {
        var user = Guid.NewGuid();
        var evt = Guid.NewGuid();
        var now = Instant.FromUtc(2026, 11, 25, 19, 0);
        int count = 0;

        await _baseFactory.RunAsUserAsync(user, async sp =>
        {
            var log = new EfReminderLog(sp.GetRequiredService<NotificationsDbContext>());
            await log.RecordAsync(new NotificationLogEntry(evt, now, ReminderStage.LeaveNow, now, now, "telegram", "first"));
            await log.RecordAsync(new NotificationLogEntry(evt, now, ReminderStage.LeaveNow, now, now, "telegram", "second"));
            count = await sp.GetRequiredService<NotificationsDbContext>().NotificationLog.CountAsync(e => e.EventId == evt);
            Assert.Equal([ReminderStage.LeaveNow], await log.SentStagesAsync(evt, now));
        });

        Assert.Equal(1, count);
    }

    [Fact]
    public async Task Notification_log_keeps_a_separate_entry_for_each_occurrence_of_an_event()
    {
        var user = Guid.NewGuid();
        var evt = Guid.NewGuid();
        var monday = Instant.FromUtc(2026, 11, 23, 7, 0);
        var tuesday = monday + Duration.FromDays(1);

        await _baseFactory.RunAsUserAsync(user, async sp =>
        {
            var log = new EfReminderLog(sp.GetRequiredService<NotificationsDbContext>());
            await log.RecordAsync(new NotificationLogEntry(evt, monday, ReminderStage.LeaveNow, monday, monday, "telegram", "mon"));
            await log.RecordAsync(new NotificationLogEntry(evt, tuesday, ReminderStage.LeaveNow, tuesday, tuesday, "telegram", "tue"));

            Assert.Equal([ReminderStage.LeaveNow], await log.SentStagesAsync(evt, monday));
            Assert.Equal([ReminderStage.LeaveNow], await log.SentStagesAsync(evt, tuesday));
            Assert.Empty(await log.SentStagesAsync(evt, tuesday + Duration.FromDays(1)));
        });
    }

    [Fact]
    public async Task The_told_plan_is_stored_per_occurrence_and_survives_a_new_request()
    {
        var user = Guid.NewGuid();
        var evt = Guid.NewGuid();
        var monday = Instant.FromUtc(2026, 11, 23, 7, 0);
        var tuesday = monday + Duration.FromDays(1);
        var told = new PlanSnapshot(monday - Duration.FromMinutes(40), "Tram:17@Stawki", false);

        await _baseFactory.RunAsUserAsync(user, async sp =>
        {
            var store = new EfPlanNoticeStore(sp.GetRequiredService<NotificationsDbContext>());
            store.Add(new PlanNotice(evt, monday, told, monday));
            await store.SaveAsync();
        });

        await _baseFactory.RunAsUserAsync(user, async sp =>
        {
            var store = new EfPlanNoticeStore(sp.GetRequiredService<NotificationsDbContext>());

            var notice = (await store.GetAsync(evt, monday))!;
            Assert.Equal(told, notice.Snapshot);
            Assert.Null(await store.GetAsync(evt, tuesday)); // another date of the same event has its own baseline

            notice.Changed(told with { LeaveAt = told.LeaveAt + Duration.FromMinutes(6) }, monday);
            await store.SaveAsync();
        });

        await _baseFactory.RunAsUserAsync(user, async sp =>
        {
            var notice = (await new EfPlanNoticeStore(sp.GetRequiredService<NotificationsDbContext>()).GetAsync(evt, monday))!;
            Assert.Equal(1, notice.Notices);
            Assert.Equal(told.LeaveAt + Duration.FromMinutes(6), notice.LeaveAt);
        });
    }

    [Fact]
    public async Task A_second_baseline_for_the_same_occurrence_is_dropped_not_fatal()
    {
        var user = Guid.NewGuid();
        var evt = Guid.NewGuid();
        var start = Instant.FromUtc(2026, 11, 23, 7, 0);
        var snapshot = new PlanSnapshot(start, "a", false);

        await _baseFactory.RunAsUserAsync(user, async sp =>
        {
            var first = new EfPlanNoticeStore(sp.GetRequiredService<NotificationsDbContext>());
            first.Add(new PlanNotice(evt, start, snapshot, start));
            await first.SaveAsync();
        });

        await _baseFactory.RunAsUserAsync(user, async sp =>
        {
            var second = new EfPlanNoticeStore(sp.GetRequiredService<NotificationsDbContext>());
            second.Add(new PlanNotice(evt, start, snapshot with { Signature = "b" }, start));
            await second.SaveAsync(); // the unique index fires; this must not throw

            Assert.Equal("a", (await second.GetAsync(evt, start))!.Signature);
        });
    }

    [Fact]
    public async Task An_announced_alert_is_remembered_updated_when_edited_and_private_to_the_user()
    {
        var user = Guid.NewGuid();
        var evt = Guid.NewGuid();
        var start = Instant.FromUtc(2026, 12, 9, 9, 15);

        await _baseFactory.RunAsUserAsync(user, async sp =>
        {
            var store = new EfAlertNoticeStore(sp.GetRequiredService<NotificationsDbContext>());
            store.Add(new AlertNotice("A/CHANGE/1", "aaaa", start, evt, start));
            store.Add(new AlertNotice("A/CHANGE/2", "bbbb", start, evt, start));
            await store.SaveAsync();
        });

        await _baseFactory.RunAsUserAsync(user, async sp =>
        {
            var store = new EfAlertNoticeStore(sp.GetRequiredService<NotificationsDbContext>());
            var found = await store.GetAsync(["A/CHANGE/1", "A/CHANGE/3"]);

            var notice = Assert.Single(found);
            Assert.Equal("aaaa", notice.Fingerprint);

            notice.Renotified("cccc", start + Duration.FromHours(1), evt, start);
            await store.SaveAsync();
        });

        await _baseFactory.RunAsUserAsync(user, async sp =>
        {
            var found = await new EfAlertNoticeStore(sp.GetRequiredService<NotificationsDbContext>()).GetAsync(["A/CHANGE/1"]);
            Assert.Equal("cccc", Assert.Single(found).Fingerprint);
        });

        // Another user has been told nothing about the same alert.
        await _baseFactory.RunAsUserAsync(Guid.NewGuid(), async sp =>
        {
            var found = await new EfAlertNoticeStore(sp.GetRequiredService<NotificationsDbContext>()).GetAsync(["A/CHANGE/1"]);
            Assert.Empty(found);
        });
    }

    [Fact]
    public async Task Announcing_the_same_alert_twice_is_dropped_not_fatal()
    {
        var user = Guid.NewGuid();
        var evt = Guid.NewGuid();
        var start = Instant.FromUtc(2026, 12, 9, 9, 15);

        await _baseFactory.RunAsUserAsync(user, async sp =>
        {
            var store = new EfAlertNoticeStore(sp.GetRequiredService<NotificationsDbContext>());
            store.Add(new AlertNotice("A/CHANGE/1", "aaaa", start, evt, start));
            await store.SaveAsync();
        });

        await _baseFactory.RunAsUserAsync(user, async sp =>
        {
            var store = new EfAlertNoticeStore(sp.GetRequiredService<NotificationsDbContext>());
            store.Add(new AlertNotice("A/CHANGE/1", "zzzz", start, evt, start));
            await store.SaveAsync(); // the unique index fires; this must not throw

            Assert.Equal("aaaa", Assert.Single(await store.GetAsync(["A/CHANGE/1"])).Fingerprint);
        });
    }

    [Fact]
    public async Task A_reminder_logged_before_recurrence_existed_counts_for_the_events_only_occurrence()
    {
        var user = Guid.NewGuid();
        var evt = Guid.NewGuid();
        var start = Instant.FromUtc(2026, 11, 26, 9, 15);

        await _baseFactory.RunAsUserAsync(user, async sp =>
        {
            var log = new EfReminderLog(sp.GetRequiredService<NotificationsDbContext>());
            await log.RecordAsync(new NotificationLogEntry(
                evt, NotificationLogEntry.LegacyOccurrence, ReminderStage.EveningBefore, start, start, "telegram", "old"));

            Assert.Equal([ReminderStage.EveningBefore], await log.SentStagesAsync(evt, start));
        });
    }

    private sealed class NoPlanProvider : ILeavePlanProvider
    {
        public Task<LeaveInfo?> GetLeaveInfoAsync(Guid eventId, Instant occurrenceStart, CancellationToken ct = default) => Task.FromResult<LeaveInfo?>(null);

        public Task<IReadOnlyList<LeaveInfo>> GetOptionsAsync(Guid eventId, Instant occurrenceStart, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<LeaveInfo>>([]);

        public Task<PlanStatus> GetPlanStatusAsync(Guid eventId, Instant occurrenceStart, CancellationToken ct = default)
            => Task.FromResult(PlanStatus.Nothing);

        public Task<PlanStatus> GetPlanStatusFromAsync(Guid eventId, Instant occurrenceStart, double latitude, double longitude, CancellationToken ct = default)
            => Task.FromResult(PlanStatus.Nothing);
    }
}
