using LateNot.Live.Contracts;
using LateNot.Notifications.Domain;
using LateNot.Notifications.Features.Reminders;
using LateNot.Planning.Contracts;
using Microsoft.Extensions.Logging.Abstractions;
using NodaTime;

namespace LateNot.Notifications.Tests;

public partial class ReminderServiceTests
{
    private readonly FakeAlerts _alerts = new();
    private readonly FakeAlertNotices _alertNotices = new();

    private static LineAlert Alert(string id, string header, string line = "M1", string? description = "Long text") =>
        new(id, header, description, [line], "Other");

    /// <summary>Same clock as the plan-watching tests: 07:30 on the 26th, leave 08:15, arrive 09:04.</summary>
    private Task<int> AlertTick(ReminderService service) => TickAt(service, 26, 7, 30);

    private string[] AlertMessages() => _channel.Sent.Where(m => m.StartsWith("Service notice")).ToArray();

    [Fact]
    public async Task An_alert_on_a_line_of_the_planned_journey_is_announced()
    {
        _alerts.All.Add(Alert("A/1", "Remont torowiska"));

        Assert.Equal(1, await AlertTick(Service()));

        Assert.Equal(
            "Service notice for your trip: Lecture (leave 08:15)\n• Metro M1: Remont torowiska",
            Assert.Single(_channel.Sent));
    }

    [Fact]
    public async Task Only_the_lines_and_time_of_the_journey_are_asked_for()
    {
        await AlertTick(Service());

        Assert.Equal(["M1"], _alerts.LastLines);       // walks are not lines
        Assert.Equal(At(26, 8, 15), _alerts.LastFrom); // from leaving
        Assert.Equal(ReminderMessagesTests.Info().ArrivesAt, _alerts.LastTo);
    }

    [Fact]
    public async Task An_alert_is_announced_once_not_every_tick_and_not_for_every_day()
    {
        _alerts.All.Add(Alert("A/1", "Remont torowiska"));
        var service = Service();

        await AlertTick(service);
        Assert.Equal(0, await TickAt(service, 26, 7, 31));
        Assert.Equal(0, await TickAt(service, 26, 7, 40));
        Assert.Single(AlertMessages());
        Assert.Equal(At(26, 10, 15), Assert.Single(_alertNotices.Stored).OccurrenceStart);

        // The next day's trip uses the same line, and the alert is still in the feed: it was already announced.
        var info = ReminderMessagesTests.Info();
        _schedule.Events.Add(new LateNot.Schedule.Contracts.EventForPlanning(info.EventId, "Lecture", At(27, 10, 15), "Europe/Warsaw", 10,
            new LateNot.Schedule.Contracts.PlaceInfo(Guid.NewGuid(), "PJATK", 52.2, 21.0)));
        _plans.ShiftToOccurrence = true;
        await TickAt(service, 27, 7, 30);

        Assert.Single(AlertMessages());
    }

    [Fact]
    public async Task An_edited_alert_is_announced_again()
    {
        _alerts.All.Add(Alert("A/1", "Remont torowiska"));
        var service = Service();
        await AlertTick(service);

        _alerts.All[0] = Alert("A/1", "Remont torowiska przedłużony");
        Assert.Equal(1, await TickAt(service, 26, 7, 31));

        Assert.Equal(2, AlertMessages().Length);
        Assert.Contains("przedłużony", AlertMessages()[1]);
        Assert.Single(_alertNotices.Stored); // updated, not duplicated
    }

    [Fact]
    public async Task A_changed_description_counts_as_an_edit_too()
    {
        _alerts.All.Add(Alert("A/1", "Objazd", description: "wersja 1"));
        var service = Service();
        await AlertTick(service);

        _alerts.All[0] = Alert("A/1", "Objazd", description: "wersja 2");
        Assert.Equal(1, await TickAt(service, 26, 7, 31));
    }

    [Fact]
    public async Task Several_new_alerts_come_in_one_message()
    {
        _alerts.All.Add(Alert("A/1", "Pierwszy"));
        _alerts.All.Add(Alert("A/2", "Drugi"));

        await AlertTick(Service());

        var message = Assert.Single(_channel.Sent);
        Assert.StartsWith("Service notices for your trip: Lecture (leave 08:15)\n• Metro M1: Pierwszy\n• Metro M1: Drugi", message);
    }

    [Fact]
    public async Task More_than_three_are_summed_up_but_all_count_as_told()
    {
        for (var i = 1; i <= 5; i++) _alerts.All.Add(Alert($"A/{i}", $"Alert {i}"));
        var service = Service();

        await AlertTick(service);

        var message = Assert.Single(_channel.Sent);
        Assert.Contains("• Metro M1: Alert 3", message);
        Assert.DoesNotContain("Alert 4", message);
        Assert.EndsWith("+2 more on your lines.", message);
        Assert.Equal(5, _alertNotices.Stored.Count);

        Assert.Equal(0, await TickAt(service, 26, 7, 31)); // the two in the "+2 more" are not announced one by one afterwards
    }

    [Fact]
    public async Task A_message_that_could_not_be_sent_is_retried_and_not_recorded()
    {
        _alerts.All.Add(Alert("A/1", "Remont"));
        var service = Service();
        _channel.Linked = false;

        Assert.Equal(0, await AlertTick(service));
        Assert.Empty(_alertNotices.Stored);

        _channel.Linked = true;
        Assert.Equal(1, await TickAt(service, 26, 7, 31));
    }

    [Fact]
    public async Task A_failing_channel_does_not_lose_the_alert()
    {
        _alerts.All.Add(Alert("A/1", "Remont"));
        var service = Service();
        _channel.Throws = true;

        Assert.Equal(0, await AlertTick(service));
        _channel.Throws = false;
        Assert.Equal(1, await TickAt(service, 26, 7, 31));
    }

    [Fact]
    public async Task Alerts_are_held_back_until_leaving_is_within_twelve_hours()
    {
        _alerts.All.Add(Alert("A/1", "Remont"));
        var service = Service();

        Assert.Equal(0, await TickAt(service, 25, 19, 0)); // 13 h 15 min before leaving
        Assert.Equal(1, await TickAt(service, 25, 20, 30)); // 11 h 45 min
        Assert.Equal("Service notice for your trip: Lecture (leave 08:15)\n• Metro M1: Remont", _channel.Sent[^1]);
    }

    [Fact]
    public async Task Nothing_is_raised_once_the_event_has_started()
    {
        _alerts.All.Add(Alert("A/1", "Remont"));
        Assert.Equal(0, await TickAt(Service(), 26, 10, 20));
    }

    [Fact]
    public async Task A_walk_only_journey_has_no_lines_to_warn_about()
    {
        _alerts.All.Add(Alert("A/1", "Remont"));
        _plans.Result = ReminderMessagesTests.WalkOnly();

        Assert.Equal(0, await AlertTick(Service()));
        Assert.Null(_alerts.LastLines);
    }

    [Fact]
    public async Task No_plan_means_no_alerts()
    {
        _alerts.All.Add(Alert("A/1", "Remont"));
        _plans.Result = null;

        Assert.Equal(0, await AlertTick(Service()));
    }

    [Fact]
    public async Task A_journey_that_is_late_is_still_checked_for_alerts()
    {
        _alerts.All.Add(Alert("A/1", "Remont"));
        _plans.Result = null;
        _plans.LateResult = Delayed(14) with { ArrivesAt = At(26, 10, 12), ArriveBy = At(26, 10, 5) };

        await AlertTick(Service());

        Assert.Equal(2, _channel.Sent.Count); // the "you will be late" heads-up and the alert
        Assert.Single(AlertMessages());
    }

    [Fact]
    public async Task A_plan_change_and_an_alert_are_two_messages_in_the_same_tick()
    {
        var service = Service();
        await AlertTick(service); // baseline

        _plans.Result = Delayed(6);
        _alerts.All.Add(Alert("A/1", "Remont"));

        Assert.Equal(2, await TickAt(service, 26, 7, 31));
        Assert.StartsWith("Plan changed", _channel.Sent[0]);
        Assert.StartsWith("Service notice", _channel.Sent[1]);
    }

    [Fact]
    public async Task The_messages_name_the_users_own_vehicle_for_the_line()
    {
        _plans.Result = ReminderMessagesTests.Info(line: "160", mode: "Bus");
        _alerts.All.Add(Alert("A/1", "Objazd", line: "160"));

        await AlertTick(Service());

        Assert.Contains("• Bus 160: Objazd", Assert.Single(_channel.Sent));
    }

    [Fact]
    public void The_fingerprint_follows_the_text_not_the_id()
    {
        var a = AlertNotifier.FingerprintOf(Alert("A/1", "h", description: "d"));

        Assert.Equal(a, AlertNotifier.FingerprintOf(Alert("A/OTHER", "h", description: "d")));
        Assert.NotEqual(a, AlertNotifier.FingerprintOf(Alert("A/1", "h2", description: "d")));
        Assert.NotEqual(a, AlertNotifier.FingerprintOf(Alert("A/1", "h", description: "d2")));
        Assert.Equal(16, a.Length);
    }

    [Fact]
    public void A_line_the_plan_does_not_use_is_shown_as_published()
    {
        var text = ReminderMessages.FormatAlerts([new LineAlert("A/1", "Objazd", null, ["N85"], "Other")], ReminderMessagesTests.Info(), 3);
        Assert.Contains("• N85: Objazd", text);
    }

    private sealed class FakeAlerts : ILiveAlerts
    {
        public List<LineAlert> All { get; } = [];
        public IReadOnlyCollection<string>? LastLines { get; private set; }
        public Instant? LastFrom { get; private set; }
        public Instant? LastTo { get; private set; }

        public IReadOnlyList<LineAlert> GetAlertsForLines(IReadOnlyCollection<string> lines, Instant from, Instant to)
        {
            (LastLines, LastFrom, LastTo) = (lines, from, to);
            return All.Where(a => a.Lines.Any(l => lines.Contains(l, StringComparer.OrdinalIgnoreCase))).ToList();
        }
    }

    private sealed class FakeAlertNotices : IAlertNoticeStore
    {
        public List<AlertNotice> Stored { get; } = [];

        public Task<IReadOnlyList<AlertNotice>> GetAsync(IReadOnlyCollection<string> alertIds, CancellationToken ct = default)
            => Task.FromResult<IReadOnlyList<AlertNotice>>(Stored.Where(n => alertIds.Contains(n.AlertId)).ToList());

        public void Add(AlertNotice notice) => Stored.Add(notice);

        public Task SaveAsync(CancellationToken ct = default) => Task.CompletedTask;
    }
}
