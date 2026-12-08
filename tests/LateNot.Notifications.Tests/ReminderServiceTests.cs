using LateNot.Notifications.Domain;
using LateNot.Notifications.Features.Reminders;
using LateNot.Planning.Contracts;
using LateNot.Schedule.Contracts;
using Microsoft.Extensions.Logging.Abstractions;
using NodaTime;

namespace LateNot.Notifications.Tests;

public partial class ReminderServiceTests
{
    private static Instant At(int day, int h, int m) => ReminderMessagesTests.Local(day, h, m);

    private readonly FakeClock _clock = new(At(25, 20, 1)); // just after the 20:00 evening reminder
    private readonly FakeSchedule _schedule = new();
    private readonly FakeLeavePlans _plans = new();
    private readonly FakeChannel _channel = new();
    private readonly FakeLog _log = new();
    private readonly FakeNotices _notices = new();
    // Close to leaving a plan is never cached, so every tick sees the latest delays.
    private readonly LeaveInfoCache _cache = new(Duration.FromMinutes(10), nearTtl: Duration.Zero);

    public ReminderServiceTests()
    {
        var info = ReminderMessagesTests.Info();
        _schedule.Events.Add(new EventForPlanning(info.EventId, "Lecture", At(26, 10, 15), "Europe/Warsaw", 10,
            new PlaceInfo(Guid.NewGuid(), "PJATK", 52.2, 21.0)));
        _plans.Result = info;
    }

    private ReminderService Service() =>
        new(_schedule, _plans, _channel, _log, _notices,
            new AlertNotifier(_alerts, _alertNotices, _channel, NullLogger<AlertNotifier>.Instance),
            _cache, _clock, NullLogger<ReminderService>.Instance);

    [Fact]
    public async Task Sends_a_due_reminder_and_records_it()
    {
        var sent = await Service().RunOnceAsync();

        Assert.Equal(1, sent);
        Assert.StartsWith("Tomorrow: Lecture\nBe at PJATK by", Assert.Single(_channel.Sent));
        var entry = Assert.Single(_log.Entries);
        Assert.Equal(ReminderStage.EveningBefore, entry.Stage);
        Assert.Equal("fake", entry.Channel);
    }

    [Fact]
    public async Task Does_not_send_the_same_reminder_twice()
    {
        var service = Service();

        await service.RunOnceAsync();
        _clock.Now += Duration.FromSeconds(30);
        var second = await service.RunOnceAsync();

        Assert.Equal(0, second);
        Assert.Single(_channel.Sent);
    }

    [Fact]
    public async Task Sends_nothing_before_a_reminder_is_due()
    {
        _clock.Now = At(25, 19, 0);

        Assert.Equal(0, await Service().RunOnceAsync());
        Assert.Empty(_channel.Sent);
    }

    [Fact]
    public async Task Sends_the_next_stage_when_it_comes_due()
    {
        var service = Service();
        await service.RunOnceAsync();

        _clock.Now = At(26, 8, 15); // leave time
        await service.RunOnceAsync();

        Assert.Equal([ReminderStage.EveningBefore, ReminderStage.LeaveNow], _log.Entries.Select(e => e.Stage));
    }

    [Fact]
    public async Task Skips_get_ready_when_90_minutes_before_the_event_is_after_the_leave_time()
    {
        // Event 10:15 Warsaw -> get ready would be 08:45, but the planned leave time (08:15) comes first, so no nudge.
        _clock.Now = At(26, 8, 45);
        Assert.Equal(0, await Service().RunOnceAsync());
    }

    [Fact]
    public async Task Sends_get_ready_for_a_short_trip_before_the_heads_up()
    {
        // Same event, but leaving at 09:30 (a 45 min trip): get ready 08:45, leaving soon 09:10, leave now 09:30.
        var info = ReminderMessagesTests.Info() with { LeaveAt = At(26, 9, 30) };
        _plans.Result = info;
        _clock.Now = At(26, 8, 46);

        await Service().RunOnceAsync();

        Assert.Equal(ReminderStage.GetReady, Assert.Single(_log.Entries).Stage);
        Assert.StartsWith("Start getting ready: Lecture is at 10:15.", Assert.Single(_channel.Sent));
    }

    [Fact]
    public async Task Keeps_the_reminder_unsent_when_the_channel_has_no_destination_yet()
    {
        _channel.Linked = false;
        var service = Service();

        Assert.Equal(0, await service.RunOnceAsync());
        Assert.Empty(_log.Entries);

        _channel.Linked = true;           // user links Telegram a minute later, still within the grace period
        _clock.Now += Duration.FromMinutes(1);
        Assert.Equal(1, await service.RunOnceAsync());
    }

    [Fact]
    public async Task A_failing_channel_is_not_recorded_and_does_not_throw()
    {
        _channel.Throws = true;

        var sent = await Service().RunOnceAsync();

        Assert.Equal(0, sent);
        Assert.Empty(_log.Entries);
    }

    [Fact]
    public async Task Planner_outage_skips_the_event_and_is_retried_next_tick()
    {
        _plans.Fail = true;
        var service = Service();
        Assert.Equal(0, await service.RunOnceAsync());

        _plans.Fail = false;
        _clock.Now += Duration.FromSeconds(30);

        Assert.Equal(1, await service.RunOnceAsync()); // failures are not cached
    }

    [Fact]
    public async Task Event_without_a_plan_gets_no_reminders()
    {
        _plans.Result = null;

        Assert.Equal(0, await Service().RunOnceAsync());
    }

    [Fact]
    public async Task Leave_info_is_cached_between_ticks()
    {
        var service = Service();

        await service.RunOnceAsync();
        _clock.Now += Duration.FromSeconds(30);
        await service.RunOnceAsync();

        Assert.Equal(1, _plans.Calls);
    }

    [Fact]
    public async Task Leave_info_is_refreshed_after_the_cache_expires()
    {
        var service = Service();

        await service.RunOnceAsync();
        _clock.Now += Duration.FromMinutes(11);
        await service.RunOnceAsync();

        Assert.Equal(2, _plans.Calls);
    }

    [Fact]
    public async Task Each_occurrence_of_a_recurring_event_gets_its_own_reminders()
    {
        // Same event (same id) on the 26th and the 27th at 10:15.
        var first = _schedule.Events[0];
        _schedule.Events.Add(first with { StartUtc = At(27, 10, 15) });
        _plans.ShiftToOccurrence = true;
        var service = Service();

        _clock.Now = At(25, 20, 1);
        await service.RunOnceAsync();   // evening before the 26th
        _clock.Now = At(26, 20, 1);
        await service.RunOnceAsync();   // evening before the 27th: must not be blocked by the 26th's log

        Assert.Equal(2, _log.Entries.Count);
        Assert.All(_log.Entries, e => Assert.Equal(ReminderStage.EveningBefore, e.Stage));
        Assert.Equal([At(26, 10, 15), At(27, 10, 15)], _log.Entries.Select(e => e.OccurrenceStart));
    }

    [Fact]
    public async Task Plans_each_occurrence_separately_instead_of_reusing_the_cached_plan_of_another()
    {
        var first = _schedule.Events[0];
        _schedule.Events.Add(first with { StartUtc = At(26, 22, 0) });   // a second occurrence later the same evening
        _plans.ShiftToOccurrence = true;
        _clock.Now = At(26, 9, 0);

        await Service().RunOnceAsync();

        Assert.Equal([At(26, 10, 15), At(26, 22, 0)], _plans.RequestedOccurrences);
    }

    private sealed class FakeClock(Instant now) : IClock
    {
        public Instant Now { get; set; } = now;
        public Instant GetCurrentInstant() => Now;
    }

    private sealed class FakeSchedule : IScheduleReader
    {
        public List<EventForPlanning> Events { get; } = [];

        public Task<EventForPlanning?> GetEventAsync(Guid eventId, Instant? occurrenceStart = null, CancellationToken ct = default)
            => Task.FromResult(Events.FirstOrDefault(e => e.Id == eventId && (occurrenceStart is null || e.StartUtc == occurrenceStart)));

        public Task<IReadOnlyList<EventForPlanning>> GetEventsStartingBetweenAsync(Instant from, Instant to, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<EventForPlanning>>(Events.Where(e => e.StartUtc >= from && e.StartUtc < to).ToList());

        public Task<PrecedingEvent?> GetPrecedingEventAsync(Instant start, Duration within, CancellationToken ct = default) => Task.FromResult<PrecedingEvent?>(null);

        public Task<PlaceInfo?> GetPlaceAsync(Guid placeId, CancellationToken ct = default) => Task.FromResult<PlaceInfo?>(null);

        public Task<PlanningSettings> GetSettingsAsync(CancellationToken ct = default) => Task.FromResult(new PlanningSettings(null, 5));
    }

    private sealed class FakeNotices : IPlanNoticeStore
    {
        public List<PlanNotice> Stored { get; } = [];

        public Task<PlanNotice?> GetAsync(Guid eventId, Instant occurrenceStart, CancellationToken ct = default)
            => Task.FromResult(Stored.FirstOrDefault(n => n.EventId == eventId && n.OccurrenceStart == occurrenceStart));

        public void Add(PlanNotice notice) => Stored.Add(notice);

        public Task SaveAsync(CancellationToken ct = default) => Task.CompletedTask;
    }

    private sealed class FakeLeavePlans : ILeavePlanProvider
    {
        public LeaveInfo? Result { get; set; }

        /// <summary>Set (with <see cref="Result"/> null) to say delays made every journey late.</summary>
        public LeaveInfo? LateResult { get; set; }
        public bool Fail { get; set; }
        public int Calls { get; private set; }

        /// <summary>Moves <see cref="Result"/> to the requested occurrence, as the real planner would plan that date.</summary>
        public bool ShiftToOccurrence { get; set; }

        public List<Instant> RequestedOccurrences { get; } = [];

        public Task<IReadOnlyList<LeaveInfo>> GetOptionsAsync(Guid eventId, Instant occurrenceStart, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<LeaveInfo>>(Result is null ? [] : [Result]);

        private LeaveInfo? For(Instant occurrenceStart)
        {
            if (Result is null || !ShiftToOccurrence) return Result;
            var delta = occurrenceStart - Result.EventStart;
            return Result with
            {
                LeaveAt = Result.LeaveAt + delta, EventStart = occurrenceStart,
                ArriveBy = Result.ArriveBy + delta, ArrivesAt = Result.ArrivesAt + delta,
            };
        }

        public Task<LeaveInfo?> GetLeaveInfoAsync(Guid eventId, Instant occurrenceStart, CancellationToken ct = default)
        {
            Calls++;
            RequestedOccurrences.Add(occurrenceStart);
            return Fail ? throw new LeavePlanUnavailableException("otp down") : Task.FromResult(For(occurrenceStart));
        }

        public Task<PlanStatus> GetPlanStatusFromAsync(Guid eventId, Instant occurrenceStart, double latitude, double longitude, CancellationToken ct = default)
            => GetPlanStatusAsync(eventId, occurrenceStart, ct);

        public Task<PlanStatus> GetPlanStatusAsync(Guid eventId, Instant occurrenceStart, CancellationToken ct = default)
        {
            Calls++;
            RequestedOccurrences.Add(occurrenceStart);
            return Fail
                ? throw new LeavePlanUnavailableException("otp down")
                : Task.FromResult(new PlanStatus(For(occurrenceStart), LateResult));
        }
    }

    private sealed class FakeChannel : INotificationChannel
    {
        public string Name => "fake";
        public bool Linked { get; set; } = true;
        public bool Throws { get; set; }
        public List<string> Sent { get; } = [];

        public Task<bool> SendAsync(string text, CancellationToken ct = default)
        {
            if (Throws) throw new InvalidOperationException("telegram down");
            if (!Linked) return Task.FromResult(false);
            Sent.Add(text);
            return Task.FromResult(true);
        }
    }

    private sealed class FakeLog : IReminderLog
    {
        public List<NotificationLogEntry> Entries { get; } = [];

        public Task<IReadOnlySet<ReminderStage>> SentStagesAsync(Guid eventId, Instant occurrenceStart, CancellationToken ct = default)
            => Task.FromResult<IReadOnlySet<ReminderStage>>(Entries
                .Where(e => e.EventId == eventId && e.OccurrenceStart == occurrenceStart).Select(e => e.Stage).ToHashSet());

        public Task RecordAsync(NotificationLogEntry entry, CancellationToken ct = default)
        {
            Entries.Add(entry);
            return Task.CompletedTask;
        }
    }
}
