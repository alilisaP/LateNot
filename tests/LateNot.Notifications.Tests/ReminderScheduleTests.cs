using LateNot.Notifications.Domain;
using NodaTime;

namespace LateNot.Notifications.Tests;

public class ReminderScheduleTests
{
    private static readonly DateTimeZone Warsaw = DateTimeZoneProviders.Tzdb["Europe/Warsaw"];
    private static readonly ReminderRules Rules = ReminderRules.Default;

    private static Instant Local(int y, int mo, int d, int h, int mi) =>
        new LocalDateTime(y, mo, d, h, mi).InZoneStrictly(Warsaw).ToInstant();

    /// <summary>The event starts 30 min after the leave time (a 30 min trip).</summary>
    private static IReadOnlyList<Reminder> Build(Instant leave, Duration? tripLength = null)
        => ReminderSchedule.Build(leave, leave + (tripLength ?? Duration.FromMinutes(30)), Warsaw, Rules);

    private static Instant DueOf(IEnumerable<Reminder> reminders, ReminderStage stage) =>
        reminders.Single(r => r.Stage == stage).DueAt;

    [Fact]
    public void Builds_evening_before_leaving_soon_and_leave_now()
    {
        var leave = Local(2026, 11, 26, 8, 15);

        var reminders = Build(leave);

        Assert.Equal(Local(2026, 11, 25, 20, 0), DueOf(reminders, ReminderStage.EveningBefore));
        Assert.Equal(Local(2026, 11, 26, 7, 55), DueOf(reminders, ReminderStage.LeavingSoon));
        Assert.Equal(leave, DueOf(reminders, ReminderStage.LeaveNow));
    }

    [Fact]
    public void Evening_reminder_stays_at_20_00_local_when_clocks_spring_forward()
    {
        // Sunday 2026-03-29 02:00 -> 03:00. Leaving Monday morning: the evening before is Sunday 20:00 CEST.
        var leave = Local(2026, 3, 30, 6, 30);

        var evening = DueOf(Build(leave), ReminderStage.EveningBefore);

        Assert.Equal(Instant.FromUtc(2026, 3, 29, 18, 0), evening); // 20:00 CEST = 18:00Z
    }

    [Fact]
    public void Evening_reminder_stays_at_20_00_local_when_clocks_fall_back()
    {
        // Sunday 2026-10-25 03:00 -> 02:00. Leaving Monday morning: the evening before is Sunday 20:00 CET.
        var leave = Local(2026, 10, 26, 7, 0);

        var evening = DueOf(Build(leave), ReminderStage.EveningBefore);

        Assert.Equal(Instant.FromUtc(2026, 10, 25, 19, 0), evening); // 20:00 CET = 19:00Z
    }

    [Fact]
    public void Leaving_just_after_midnight_still_reminds_on_the_previous_evening()
    {
        var leave = Local(2026, 11, 26, 0, 30);

        var evening = DueOf(Build(leave), ReminderStage.EveningBefore);

        Assert.Equal(Local(2026, 11, 25, 20, 0), evening);
    }

    [Fact]
    public void Nothing_is_due_before_the_first_reminder()
    {
        var leave = Local(2026, 11, 26, 8, 15);
        var reminders = Build(leave);

        Assert.Empty(ReminderSchedule.Pending(reminders, new HashSet<ReminderStage>(), Local(2026, 11, 25, 19, 59), Rules));
    }

    [Fact]
    public void A_due_reminder_is_returned_once_it_has_not_been_sent()
    {
        var leave = Local(2026, 11, 26, 8, 15);
        var reminders = Build(leave);
        var now = Local(2026, 11, 25, 20, 1);

        var pending = ReminderSchedule.Pending(reminders, new HashSet<ReminderStage>(), now, Rules);

        Assert.Equal(ReminderStage.EveningBefore, Assert.Single(pending).Stage);
    }

    [Fact]
    public void A_sent_reminder_is_not_returned_again()
    {
        var leave = Local(2026, 11, 26, 8, 15);
        var reminders = Build(leave);
        var now = Local(2026, 11, 25, 20, 1);

        var pending = ReminderSchedule.Pending(reminders, new HashSet<ReminderStage> { ReminderStage.EveningBefore }, now, Rules);

        Assert.Empty(pending);
    }

    [Fact]
    public void A_reminder_missed_by_more_than_the_grace_period_is_dropped()
    {
        var leave = Local(2026, 11, 26, 8, 15);
        var reminders = Build(leave);

        // The app was off from 20:00 to 21:00 the evening before.
        var pending = ReminderSchedule.Pending(reminders, new HashSet<ReminderStage>(), Local(2026, 11, 25, 21, 0), Rules);

        Assert.Empty(pending);
    }

    [Fact]
    public void When_several_are_due_only_the_latest_stage_is_sent()
    {
        var leave = Local(2026, 11, 26, 8, 15);
        var reminders = Build(leave);
        var narrow = Rules with { Grace = Duration.FromMinutes(30) };

        // 08:16: both "leaving soon" (07:55) and "leave now" (08:15) are within the 30 min grace.
        var pending = ReminderSchedule.Pending(reminders, new HashSet<ReminderStage>(), Local(2026, 11, 26, 8, 16), narrow);

        Assert.Equal(ReminderStage.LeaveNow, Assert.Single(pending).Stage);
    }

    [Fact]
    public void An_earlier_stage_is_not_sent_after_a_later_one()
    {
        var leave = Local(2026, 11, 26, 8, 15);
        var reminders = Build(leave);
        var wide = Rules with { Grace = Duration.FromHours(1) };

        var pending = ReminderSchedule.Pending(
            reminders, new HashSet<ReminderStage> { ReminderStage.LeaveNow }, Local(2026, 11, 26, 8, 16), wide);

        Assert.Empty(pending);
    }

    // --- "start getting ready" ---

    [Fact]
    public void Get_ready_is_due_90_minutes_before_the_event_starts()
    {
        var leave = Local(2026, 11, 26, 8, 15);
        var eventStart = Local(2026, 11, 26, 9, 0);

        var reminders = ReminderSchedule.Build(leave, eventStart, Warsaw, Rules);

        Assert.Equal(Local(2026, 11, 26, 7, 30), DueOf(reminders, ReminderStage.GetReady));
    }

    [Fact]
    public void Reminders_are_in_chronological_order_with_get_ready_between_evening_and_leaving_soon()
    {
        var reminders = Build(Local(2026, 11, 26, 8, 15));

        Assert.Equal(
            [ReminderStage.EveningBefore, ReminderStage.GetReady, ReminderStage.LeavingSoon, ReminderStage.LeaveNow],
            reminders.Select(r => r.Stage));
    }

    [Fact]
    public void Get_ready_is_left_out_when_it_would_not_come_before_the_leaving_soon_heads_up()
    {
        // A 3 hour trip: 90 min before the event is after the leave time, too late to help.
        var reminders = Build(Local(2026, 11, 26, 8, 15), tripLength: Duration.FromHours(3));

        Assert.DoesNotContain(reminders, r => r.Stage == ReminderStage.GetReady);
        Assert.Equal(3, reminders.Count);
    }

    [Fact]
    public void Get_ready_is_sent_when_due_and_only_once()
    {
        var leave = Local(2026, 11, 26, 8, 15);
        var reminders = Build(leave);                                   // event 08:45 -> get ready 07:15
        var now = Local(2026, 11, 26, 7, 16);

        var first = ReminderSchedule.Pending(reminders, new HashSet<ReminderStage>(), now, Rules);
        var again = ReminderSchedule.Pending(reminders, new HashSet<ReminderStage> { ReminderStage.GetReady }, now, Rules);

        Assert.Equal(ReminderStage.GetReady, Assert.Single(first).Stage);
        Assert.Empty(again);
    }

    [Fact]
    public void Get_ready_is_not_sent_after_leaving_soon_was_already_sent()
    {
        var leave = Local(2026, 11, 26, 8, 15);
        var reminders = Build(leave);
        var wide = Rules with { Grace = Duration.FromHours(2) };

        var pending = ReminderSchedule.Pending(
            reminders, new HashSet<ReminderStage> { ReminderStage.LeavingSoon }, Local(2026, 11, 26, 7, 56), wide);

        Assert.Empty(pending); // get ready (07:15) is older than the heads-up (07:55) that already went out
    }

    [Fact]
    public void The_four_stages_keep_stable_stored_numbers()
    {
        // These ints are stored in notification_log; changing them would reinterpret old rows.
        Assert.Equal(1, (int)ReminderStage.EveningBefore);
        Assert.Equal(2, (int)ReminderStage.LeavingSoon);
        Assert.Equal(3, (int)ReminderStage.LeaveNow);
        Assert.Equal(4, (int)ReminderStage.GetReady);
    }

    [Fact]
    public void Get_ready_can_be_left_out_for_a_journey_that_starts_at_the_previous_event()
    {
        var leave = Local(2026, 11, 26, 18, 0);
        var eventStart = leave + Duration.FromMinutes(45);   // get-ready would be due at 17:15, well before "leaving soon"

        var with = ReminderSchedule.Build(leave, eventStart, Warsaw, Rules);
        var without = ReminderSchedule.Build(leave, eventStart, Warsaw, Rules, includeGetReady: false);

        Assert.Contains(with, r => r.Stage == ReminderStage.GetReady);
        Assert.DoesNotContain(without, r => r.Stage == ReminderStage.GetReady);
        Assert.Equal(3, without.Count);
    }
}
