using LateNot.Notifications.Domain;
using LateNot.Notifications.Features.Reminders;
using LateNot.Planning.Contracts;
using LateNot.Schedule.Contracts;
using NodaTime;

namespace LateNot.Notifications.Tests;

/// <summary>Re-planning: telling the user when the plan they were last told is no longer the plan. Shares the fakes of <see cref="ReminderServiceTests"/>.</summary>
public partial class ReminderServiceTests
{
    // The lecture is on the 26th at 10:15; the plan says leave at 08:15 (the metro ride is steps[1]).
    private static readonly Instant Occurrence = At(26, 10, 15);

    /// <summary>The same journey with the metro running <paramref name="minutes"/> late: leave, ride and arrival all move.</summary>
    private static LeaveInfo Delayed(int minutes)
    {
        var info = ReminderMessagesTests.Info();
        var by = Duration.FromMinutes(minutes);
        return info with
        {
            LeaveAt = info.LeaveAt + by,
            ArrivesAt = info.ArrivesAt + by,
            Steps = info.Steps.Select(s => s.IsWalk ? s : s with { Start = s.Start + by, End = s.End + by, Delay = by }).ToList(),
        };
    }

    private async Task<int> TickAt(ReminderService service, int day, int hour, int minute)
    {
        _clock.Now = At(day, hour, minute);
        return await service.RunOnceAsync();
    }

    private string[] ChangeMessages() => _channel.Sent.Where(m => !m.StartsWith("Tomorrow") && !m.StartsWith("Leave")).ToArray();

    [Fact]
    public async Task The_first_sighting_inside_the_window_sets_a_silent_baseline()
    {
        var service = Service();

        Assert.Equal(0, await TickAt(service, 26, 7, 30));

        Assert.Empty(_channel.Sent);
        var notice = Assert.Single(_notices.Stored);
        Assert.Equal(At(26, 8, 15), notice.LeaveAt);
        Assert.Equal(0, notice.Notices);
    }

    [Fact]
    public async Task Nothing_is_stored_while_leaving_is_more_than_an_hour_away()
    {
        Assert.Equal(0, await TickAt(Service(), 26, 6, 0));
        Assert.Empty(_notices.Stored);
    }

    [Fact]
    public async Task A_delay_that_moves_the_leave_time_sends_a_changed_plan_message()
    {
        var service = Service();
        await TickAt(service, 26, 7, 30);

        _plans.Result = Delayed(6);
        var sent = await TickAt(service, 26, 7, 31);

        Assert.Equal(1, sent);
        var message = Assert.Single(_channel.Sent);
        Assert.StartsWith("Plan changed: Lecture\nLeave at 08:21 instead of 08:15 (6 min later).\nMetro M1 is running 6 min late.\nBe at PJATK by 10:05.", message);
        Assert.Contains("• Metro M1 towards Młociny, departs 08:37 (+6 min late)", message);
        Assert.Equal(1, _notices.Stored.Single().Notices);
        Assert.Equal(At(26, 8, 21), _notices.Stored.Single().LeaveAt);
    }

    [Fact]
    public async Task A_shift_under_two_minutes_is_not_worth_a_message()
    {
        var service = Service();
        await TickAt(service, 26, 7, 30);

        _plans.Result = Delayed(1);

        Assert.Equal(0, await TickAt(service, 26, 7, 31));
        Assert.Empty(_channel.Sent);
    }

    [Fact]
    public async Task The_same_plan_is_never_announced_twice()
    {
        var service = Service();
        await TickAt(service, 26, 7, 30);
        _plans.Result = Delayed(6);
        await TickAt(service, 26, 7, 31);

        Assert.Equal(0, await TickAt(service, 26, 7, 32));
        Assert.Equal(0, await TickAt(service, 26, 7, 40));
        Assert.Single(_channel.Sent);
    }

    [Fact]
    public async Task Messages_come_at_least_three_minutes_apart()
    {
        var service = Service();
        await TickAt(service, 26, 7, 30);
        _plans.Result = Delayed(6);
        await TickAt(service, 26, 7, 31);

        _plans.Result = Delayed(12); // grows again a minute later: too soon
        Assert.Equal(0, await TickAt(service, 26, 7, 32));

        Assert.Equal(1, await TickAt(service, 26, 7, 34)); // three minutes after the first message
        Assert.Equal(2, _channel.Sent.Count);
        Assert.Contains("Leave at 08:27 instead of 08:21", _channel.Sent[1]);
    }

    [Fact]
    public async Task At_most_four_change_messages_per_occurrence()
    {
        var service = Service();
        await TickAt(service, 26, 7, 30);

        for (var i = 1; i <= 6; i++)
        {
            _plans.Result = Delayed(i * 3);
            await TickAt(service, 26, 7, 30 + i * 4);
        }

        Assert.Equal(4, _channel.Sent.Count);
        Assert.Equal(4, _notices.Stored.Single().Notices);
    }

    [Fact]
    public async Task A_different_recommended_route_is_announced_as_such()
    {
        var service = Service();
        await TickAt(service, 26, 7, 30);

        var bus = ReminderMessagesTests.Info(line: "160", mode: "Bus");
        _plans.Result = bus with
        {
            LeaveAt = bus.LeaveAt - Duration.FromMinutes(10),
            Steps = bus.Steps.Select(s => s.IsWalk ? s : s with { Delay = Duration.Zero }).ToList(),
        };
        await TickAt(service, 26, 7, 31);

        var message = Assert.Single(_channel.Sent);
        Assert.StartsWith("Plan changed: Lecture\nTake Bus 160 instead. Leave at 08:05 (was 08:15).", message);
    }

    [Fact]
    public async Task When_delays_make_every_journey_late_the_user_is_told_once()
    {
        var service = Service();
        await TickAt(service, 26, 7, 30);

        _plans.Result = null;
        var late = Delayed(14);
        _plans.LateResult = late with { ArrivesAt = At(26, 10, 12), ArriveBy = At(26, 10, 5) };
        await TickAt(service, 26, 7, 31);
        Assert.Equal(0, await TickAt(service, 26, 7, 40)); // still late: already told

        var message = Assert.Single(_channel.Sent);
        Assert.StartsWith("Heads-up: you will be late for Lecture\nWith the current delays the best journey arrives 10:12, 7 min after 10:05.", message);
        Assert.Contains("Best option: leave at 08:29.", message);
    }

    [Fact]
    public async Task A_journey_that_works_again_after_being_late_is_announced()
    {
        var service = Service();
        await TickAt(service, 26, 7, 30);
        _plans.Result = null;
        _plans.LateResult = Delayed(14) with { ArrivesAt = At(26, 10, 12), ArriveBy = At(26, 10, 5) };
        await TickAt(service, 26, 7, 31);

        _plans.LateResult = null;
        _plans.Result = Delayed(3);
        await TickAt(service, 26, 7, 40);

        Assert.Equal(2, _channel.Sent.Count);
        Assert.StartsWith("Back on track: Lecture\nA journey arrives in time again. Leave at 08:18.", _channel.Sent[1]);
    }

    [Fact]
    public async Task Late_with_no_earlier_message_is_still_told()
    {
        // No baseline exists and the very first sighting is already hopeless: staying silent would hide the one thing worth saying.
        _plans.Result = null;
        _plans.LateResult = Delayed(14) with { ArrivesAt = At(26, 10, 12), ArriveBy = At(26, 10, 5) };

        Assert.Equal(1, await TickAt(Service(), 26, 7, 30));
        Assert.StartsWith("Heads-up: you will be late", Assert.Single(_channel.Sent));
    }

    [Fact]
    public async Task A_staged_reminder_becomes_the_baseline()
    {
        var service = Service();
        await TickAt(service, 26, 7, 55); // leaving soon is due: sent with leave time 08:15

        Assert.Equal(ReminderStage.LeavingSoon, Assert.Single(_log.Entries).Stage);
        Assert.Equal(At(26, 8, 15), Assert.Single(_notices.Stored).LeaveAt);

        _plans.Result = Delayed(6);
        await TickAt(service, 26, 7, 56);

        Assert.Contains("Leave at 08:21 instead of 08:15", _channel.Sent[1]);
        Assert.Equal(1, _notices.Stored.Single().Notices); // the staged reminder itself does not count as a change message
    }

    [Fact]
    public async Task The_evening_before_reminder_is_the_baseline_for_the_next_morning()
    {
        var service = Service();
        await service.RunOnceAsync(); // 20:01 on the 25th: evening reminder says leave 08:15
        Assert.Equal(At(26, 8, 15), Assert.Single(_notices.Stored).LeaveAt);

        _plans.Result = Delayed(8);
        await TickAt(service, 26, 7, 30);

        Assert.Contains("Leave at 08:23 instead of 08:15 (8 min later)", _channel.Sent[1]);
    }

    [Fact]
    public async Task Once_leave_now_was_sent_the_plan_is_left_alone()
    {
        var service = Service();
        await TickAt(service, 26, 8, 15); // leave now goes out
        Assert.Equal(ReminderStage.LeaveNow, Assert.Single(_log.Entries).Stage);

        _plans.Result = Delayed(6);
        Assert.Equal(0, await TickAt(service, 26, 8, 16));

        Assert.Single(_channel.Sent);
    }

    [Fact]
    public async Task Nothing_is_said_once_the_event_has_started()
    {
        var service = Service();
        await TickAt(service, 26, 9, 55);
        _plans.Result = Delayed(6);

        Assert.Equal(0, await TickAt(service, 26, 10, 20));
    }

    [Fact]
    public async Task A_message_that_could_not_be_sent_leaves_the_baseline_alone_and_is_retried()
    {
        var service = Service();
        await TickAt(service, 26, 7, 30);
        _plans.Result = Delayed(6);
        _channel.Linked = false;

        Assert.Equal(0, await TickAt(service, 26, 7, 31));
        Assert.Equal(At(26, 8, 15), _notices.Stored.Single().LeaveAt);
        Assert.Equal(0, _notices.Stored.Single().Notices);

        _channel.Linked = true;
        Assert.Equal(1, await TickAt(service, 26, 7, 32));
        Assert.Contains("instead of 08:15", Assert.Single(_channel.Sent));
    }

    [Fact]
    public async Task A_failing_channel_does_not_stop_the_tick_or_lose_the_change()
    {
        var service = Service();
        await TickAt(service, 26, 7, 30);
        _plans.Result = Delayed(6);
        _channel.Throws = true;

        Assert.Equal(0, await TickAt(service, 26, 7, 31));

        _channel.Throws = false;
        Assert.Equal(1, await TickAt(service, 26, 7, 32));
    }

    [Fact]
    public async Task No_plan_means_no_notice_and_no_message()
    {
        _plans.Result = null;

        Assert.Equal(0, await TickAt(Service(), 26, 7, 30));
        Assert.Empty(_notices.Stored);
    }

    [Fact]
    public async Task An_unavailable_planner_skips_the_tick_without_touching_the_baseline()
    {
        var service = Service();
        await TickAt(service, 26, 7, 30);
        _plans.Fail = true;

        Assert.Equal(0, await TickAt(service, 26, 7, 31));
        Assert.Equal(At(26, 8, 15), _notices.Stored.Single().LeaveAt);
    }

    [Fact]
    public async Task Each_occurrence_has_its_own_baseline()
    {
        var info = ReminderMessagesTests.Info();
        _schedule.Events.Add(new EventForPlanning(info.EventId, "Lecture", At(27, 10, 15), "Europe/Warsaw", 10,
            new PlaceInfo(Guid.NewGuid(), "PJATK", 52.2, 21.0)));
        _plans.ShiftToOccurrence = true;
        var service = Service();

        await TickAt(service, 27, 7, 30); // only the 27th is inside the window

        var notice = Assert.Single(_notices.Stored);
        Assert.Equal(At(27, 10, 15), notice.OccurrenceStart);
    }
}

public class PlanChangeDetectorTests
{
    private static readonly Instant Now = Instant.FromUtc(2026, 11, 26, 7, 0);
    private static readonly ChangeRules Rules = ChangeRules.Default;
    private static PlanSnapshot Plan(int leaveMinutesFromNow, string signature = "Tram:17@A", bool late = false) =>
        new(Now + Duration.FromMinutes(leaveMinutesFromNow), signature, late);

    private static PlanChange? Detect(PlanSnapshot previous, PlanSnapshot current, ChangeHistory? history = null) =>
        PlanChangeDetector.Detect(previous, current, history ?? ChangeHistory.None, Now, Rules);

    [Theory]
    [InlineData(2, PlanChangeKind.LeaveTimeMoved)]
    [InlineData(-2, PlanChangeKind.LeaveTimeMoved)]
    [InlineData(30, PlanChangeKind.LeaveTimeMoved)]
    public void A_shift_of_two_minutes_or_more_is_a_change(int shiftMinutes, PlanChangeKind expected)
        => Assert.Equal(expected, Detect(Plan(30), Plan(30 + shiftMinutes))!.Kind);

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(-1)]
    public void A_smaller_shift_is_not(int shiftMinutes) => Assert.Null(Detect(Plan(30), Plan(30 + shiftMinutes)));

    [Fact]
    public void A_different_route_is_a_change_even_at_the_same_time()
        => Assert.Equal(PlanChangeKind.RouteChanged, Detect(Plan(30), Plan(30, "Bus:160@B"))!.Kind);

    [Fact]
    public void Becoming_late_is_a_change_and_staying_late_is_not()
    {
        Assert.Equal(PlanChangeKind.CannotMakeIt, Detect(Plan(30), Plan(30, late: true))!.Kind);
        Assert.Null(Detect(Plan(30, late: true), Plan(40, late: true)));
    }

    [Fact]
    public void A_journey_that_works_again_is_a_change()
        => Assert.Equal(PlanChangeKind.BackOnTrack, Detect(Plan(30, late: true), Plan(32))!.Kind);

    [Fact]
    public void Nothing_is_reported_while_leaving_is_further_away_than_the_window()
        => Assert.Null(Detect(Plan(90), Plan(100)));

    [Fact]
    public void The_window_edge_counts()
        => Assert.NotNull(Detect(Plan(55), Plan(60)));

    [Fact]
    public void Throttling_by_gap_and_by_count()
    {
        Assert.Null(Detect(Plan(30), Plan(40), new ChangeHistory(1, Now - Duration.FromMinutes(2))));
        Assert.NotNull(Detect(Plan(30), Plan(40), new ChangeHistory(1, Now - Duration.FromMinutes(3))));
        Assert.Null(Detect(Plan(30), Plan(40), new ChangeHistory(4, Now - Duration.FromHours(1))));
        Assert.NotNull(Detect(Plan(30), Plan(40), new ChangeHistory(3, Now - Duration.FromHours(1))));
    }

    [Fact]
    public void The_change_carries_both_plans()
    {
        var change = Detect(Plan(30), Plan(40))!;
        Assert.Equal(Plan(30), change.Previous);
        Assert.Equal(Plan(40), change.Current);
    }

    [Fact]
    public void The_signature_names_the_rides_but_not_the_walks_or_times()
    {
        var info = ReminderMessagesTests.Info();
        Assert.Equal("Subway:M1@Stokłosy", PlanSnapshot.SignatureOf(info));
        Assert.Equal("", PlanSnapshot.SignatureOf(ReminderMessagesTests.WalkOnly()));
    }

    [Fact]
    public void A_snapshot_comes_from_the_on_time_plan_or_else_the_late_one()
    {
        var info = ReminderMessagesTests.Info();

        Assert.False(PlanSnapshot.From(new PlanStatus(info, null))!.Late);
        Assert.True(PlanSnapshot.From(new PlanStatus(null, info))!.Late);
        Assert.Null(PlanSnapshot.From(PlanStatus.Nothing));
    }
}

public class PlanNoticeTests
{
    private static readonly Instant Now = Instant.FromUtc(2026, 11, 26, 7, 0);

    [Fact]
    public void Told_replaces_the_baseline_without_counting_a_notice_and_changed_counts_one()
    {
        var notice = new PlanNotice(Guid.NewGuid(), Now, new PlanSnapshot(Now, "a", false), Now);

        notice.Told(new PlanSnapshot(Now + Duration.FromMinutes(5), "b", false), Now);
        Assert.Equal(0, notice.Notices);
        Assert.Equal("b", notice.Signature);

        notice.Changed(new PlanSnapshot(Now + Duration.FromMinutes(9), "c", true), Now + Duration.FromMinutes(1));
        Assert.Equal(1, notice.Notices);
        Assert.Equal(Now + Duration.FromMinutes(1), notice.LastNoticeAt);
        Assert.Equal(new PlanSnapshot(Now + Duration.FromMinutes(9), "c", true), notice.Snapshot);
        Assert.Equal(new ChangeHistory(1, Now + Duration.FromMinutes(1)), notice.History);
    }
}
