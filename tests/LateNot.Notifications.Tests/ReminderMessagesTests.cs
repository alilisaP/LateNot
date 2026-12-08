using LateNot.Notifications.Domain;
using LateNot.Planning.Contracts;
using LateNot.Schedule.Contracts;
using NodaTime;

namespace LateNot.Notifications.Tests;

public class ReminderMessagesTests
{
    private static readonly DateTimeZone Warsaw = DateTimeZoneProviders.Tzdb["Europe/Warsaw"];

    internal static Instant Local(int d, int h, int m) => new LocalDateTime(2026, 11, d, h, m).InZoneStrictly(Warsaw).ToInstant();

    private static LeaveStep Walk(string from, string to, Instant start, int minutes) =>
        new("Walk", null, null, from, to, start, start + Duration.FromMinutes(minutes));

    private static LeaveStep Ride(string mode, string line, string headsign, string from, string to, Instant start, int minutes) =>
        new(mode, line, headsign, from, to, start, start + Duration.FromMinutes(minutes));

    private static LeaveInfo WithSteps(Instant arrives, params LeaveStep[] steps) => new(
        Guid.NewGuid(), "Lecture", "Home", "PJATK", "Europe/Warsaw",
        LeaveAt: Local(26, 8, 15), EventStart: Local(26, 10, 15), ArriveBy: Local(26, 10, 5), ArrivesAt: arrives, Steps: steps);

    /// <summary>Leave 08:15; walk 9 min to Stokłosy; M1 08:31 to Politechnika (08:51); walk 13 min to PJATK; arrive 09:04.</summary>
    internal static LeaveInfo Info(string line = "M1", string mode = "Subway") => WithSteps(Local(26, 9, 4),
        Walk("Home", "Stokłosy", Local(26, 8, 22), 9),
        Ride(mode, line, "Młociny", "Stokłosy", "Politechnika", Local(26, 8, 31), 20),
        Walk("Politechnika", "PJATK", Local(26, 8, 51), 13));

    internal static LeaveInfo WalkOnly() => WithSteps(Local(26, 8, 40), Walk("Home", "PJATK", Local(26, 8, 15), 25));

    [Fact]
    public void Leave_now_is_a_headline_then_one_step_per_line()
    {
        var text = ReminderMessages.Format(ReminderStage.LeaveNow, Info(), Local(26, 8, 15));

        Assert.Equal(
            "Leave now: Lecture\n" +
            "Be at PJATK by 10:05.\n" +
            "\n" +
            "• Walk 9 min to Stokłosy\n" +
            "• Metro M1 towards Młociny, departs 08:31\n" +
            "• Get off at Politechnika (08:51)\n" +
            "• Walk 13 min to PJATK\n" +
            "• Arrive 09:04",
            text);
    }

    [Fact]
    public void Evening_before_names_the_origin_and_the_leave_time()
    {
        var text = ReminderMessages.Format(ReminderStage.EveningBefore, Info(), Local(25, 20, 0));

        Assert.StartsWith("Tomorrow: Lecture\nBe at PJATK by 10:05. Leave from Home at 08:15.\n\n• Walk 9 min", text);
    }

    [Fact]
    public void Times_are_in_the_event_zone_not_utc()
    {
        // 08:15 Warsaw in November is 07:15 UTC; the text must say 08:15.
        var text = ReminderMessages.Format(ReminderStage.EveningBefore, Info(), Local(25, 20, 0));

        Assert.Contains("at 08:15", text);
        Assert.DoesNotContain("07:15", text);
    }

    [Fact]
    public void Leaving_soon_says_how_many_minutes_remain_and_when()
    {
        var text = ReminderMessages.Format(ReminderStage.LeavingSoon, Info(), Local(26, 7, 55));

        Assert.StartsWith("Leave in 20 min (at 08:15): Lecture\nBe at PJATK by 10:05.", text);
    }

    [Fact]
    public void Leaving_soon_never_shows_negative_minutes()
    {
        var text = ReminderMessages.Format(ReminderStage.LeavingSoon, Info(), Local(26, 8, 20));

        Assert.StartsWith("Leave in 0 min", text);
    }

    [Theory]
    [InlineData("Tram", "33", "Tram")]
    [InlineData("Bus", "160", "Bus")]
    [InlineData("Subway", "M1", "Metro")]
    [InlineData("Rail", "S2", "Train")]
    public void Vehicle_type_is_named_in_front_of_the_line(string mode, string line, string expected)
    {
        var text = ReminderMessages.Format(ReminderStage.LeaveNow, Info(line, mode), Local(26, 8, 15));

        Assert.Contains($"• {expected} {line} towards Młociny, departs 08:31", text);
    }

    [Fact]
    public void Walk_only_trip_has_no_vehicle_step()
    {
        var text = ReminderMessages.Format(ReminderStage.LeaveNow, WalkOnly(), Local(26, 8, 15));

        Assert.EndsWith("• Walk 25 min to PJATK\n• Arrive 08:40", text);
        Assert.DoesNotContain("departs", text);
    }

    [Fact]
    public void Gets_off_at_the_final_stop_of_the_ride_not_the_vehicles_terminus()
    {
        // Tram 33 runs towards Kielecka, but this passenger gets off at Rondo ONZ.
        var info = WithSteps(Local(26, 9, 4),
            Walk("Home", "Stawki", Local(26, 8, 22), 9),
            Ride("Tram", "33", "Kielecka", "Stawki", "Rondo ONZ", Local(26, 8, 31), 8),
            Walk("Rondo ONZ", "PJATK", Local(26, 8, 39), 6));

        var text = ReminderMessages.Format(ReminderStage.LeaveNow, info, Local(26, 8, 15));

        Assert.Contains("• Tram 33 towards Kielecka, departs 08:31\n• Get off at Rondo ONZ (08:39)\n• Walk 6 min to PJATK", text);
    }

    [Fact]
    public void Every_leg_is_listed_when_the_trip_has_a_transfer()
    {
        var info = WithSteps(Local(26, 9, 10),
            Walk("Home", "Stop A", Local(26, 8, 22), 5),
            Ride("Bus", "160", "Centrum", "Stop A", "Stop B", Local(26, 8, 27), 10),
            Ride("Tram", "17", "Gocław", "Stop B", "Stop C", Local(26, 8, 42), 20),
            Walk("Stop C", "PJATK", Local(26, 9, 2), 8));

        var text = ReminderMessages.Format(ReminderStage.LeaveNow, info, Local(26, 8, 15));

        Assert.Equal(
            "• Walk 5 min to Stop A\n" +
            "• Bus 160 towards Centrum, departs 08:27\n" +
            "• Get off at Stop B (08:37)\n" +
            "• Tram 17 towards Gocław, departs 08:42\n" +
            "• Get off at Stop C (09:02)\n" +
            "• Walk 8 min to PJATK\n" +
            "• Arrive 09:10",
            text[(text.IndexOf("•", StringComparison.Ordinal))..]);
    }

    [Fact]
    public void Event_entry_has_the_event_then_leave_time_then_steps()
    {
        var evt = new EventForPlanning(Guid.NewGuid(), "Lecture", Local(26, 10, 15), "Europe/Warsaw", 10,
            new PlaceInfo(Guid.NewGuid(), "PJATK", 52.2, 21.0));

        var text = ReminderMessages.FormatEventLine(evt, Info());

        Assert.Equal(
            "10:15 Lecture\n" +
            "at PJATK\n" +
            "Leave at 08:15\n" +
            "\n" +
            "• Walk 9 min to Stokłosy\n" +
            "• Metro M1 towards Młociny, departs 08:31\n" +
            "• Get off at Politechnika (08:51)\n" +
            "• Walk 13 min to PJATK\n" +
            "• Arrive 09:04",
            text);
    }

    [Fact]
    public void Event_entry_without_a_plan_explains_why()
    {
        var evt = new EventForPlanning(Guid.NewGuid(), "Lecture", Local(26, 10, 15), "Europe/Warsaw", 10,
            new PlaceInfo(Guid.NewGuid(), "PJATK", 52.2, 21.0));

        var text = ReminderMessages.FormatEventLine(evt, null, "no route");

        Assert.Equal("10:15 Lecture\nat PJATK\nno route", text);
    }

    // --- fallback line ---

    private static LeaveInfo WithFallback(LeaveInfo info, string from, int departH, int departM, Instant arrives) =>
        info with { Fallback = new LeaveFallback(Ride("Subway", "M1", "Młociny", from, "Politechnika", Local(26, departH, departM), 20), arrives) };

    [Fact]
    public void Leave_now_ends_with_what_to_take_if_the_vehicle_is_missed()
    {
        var info = WithFallback(Info(), "Stokłosy", 8, 41, Local(26, 9, 14));

        var text = ReminderMessages.Format(ReminderStage.LeaveNow, info, Local(26, 8, 15));

        Assert.EndsWith("\n\nIf you miss it: Metro M1 at 08:41, arrive 09:14 (still on time)", text);
    }

    [Fact]
    public void Fallback_says_how_late_it_arrives_when_it_misses_the_deadline()
    {
        var info = WithFallback(Info(), "Stokłosy", 8, 41, Local(26, 10, 12)); // deadline 10:05

        var text = ReminderMessages.Format(ReminderStage.LeavingSoon, info, Local(26, 7, 55));

        Assert.EndsWith("If you miss it: Metro M1 at 08:41, arrive 10:12 (7 min late)", text);
    }

    [Fact]
    public void Fallback_names_the_boarding_stop_only_when_it_differs_from_the_planned_one()
    {
        var info = WithFallback(Info(), "Imielin", 8, 45, Local(26, 9, 14));

        var text = ReminderMessages.Format(ReminderStage.LeaveNow, info, Local(26, 8, 15));

        Assert.Contains("Metro M1 from Imielin at 08:45", text);
    }

    [Fact]
    public void Evening_before_has_no_fallback_line()
    {
        var info = WithFallback(Info(), "Stokłosy", 8, 41, Local(26, 9, 14));

        var text = ReminderMessages.Format(ReminderStage.EveningBefore, info, Local(25, 20, 0));

        Assert.DoesNotContain("If you miss it", text);
    }

    [Fact]
    public void No_fallback_means_no_fallback_line()
    {
        var text = ReminderMessages.Format(ReminderStage.LeaveNow, Info(), Local(26, 8, 15));

        Assert.DoesNotContain("If you miss it", text);
    }

    // --- /options ---

    [Fact]
    public void Options_lists_each_journey_with_leave_arrive_vehicles_transfers_and_walking()
    {
        var direct = Info();                                                    // Metro M1, 9 + 13 = 22 min walking
        var transfer = (WithSteps(Local(26, 9, 20),
            Walk("Home", "Stop A", Local(26, 8, 10), 5),
            Ride("Bus", "160", "Centrum", "Stop A", "Stop B", Local(26, 8, 15), 10),
            Ride("Tram", "17", "Gocław", "Stop B", "Stop C", Local(26, 8, 30), 20),
            Walk("Stop C", "PJATK", Local(26, 8, 50), 30))) with { LeaveAt = Local(26, 8, 5) };

        var text = ReminderMessages.FormatOptions([direct, transfer]);

        Assert.Equal(
            "Options for Lecture (be at PJATK by 10:05):\n" +
            "\n" +
            "1. Leave 08:15, arrive 09:04 (recommended)\n" +
            "   Metro M1 · direct · walk 22 min\n" +
            "\n" +
            "2. Leave 08:05, arrive 09:20\n" +
            "   Bus 160 → Tram 17 · 1 transfer · walk 35 min",
            text);
    }

    [Fact]
    public void Options_for_a_walk_only_trip_says_so()
    {
        var text = ReminderMessages.FormatOptions([WalkOnly()]);

        Assert.Contains("Walk only · walk 25 min", text);
    }

    [Fact]
    public void Options_without_any_journey_says_so()
        => Assert.Equal("No journey arrives in time.", ReminderMessages.FormatOptions([]));

    // --- "start getting ready" ---

    [Fact]
    public void Get_ready_is_short_and_says_when_the_event_starts_and_when_to_leave()
    {
        // Event 10:15, leave 08:15; the nudge goes out at 08:45 - 90 min, here assumed at 07:24 (51 min before leaving).
        var text = ReminderMessages.Format(ReminderStage.GetReady, Info(), Local(26, 7, 24));

        Assert.Equal("Start getting ready: Lecture is at 10:15.\nLeave from Home at 08:15 (in 51 min).", text);
    }

    [Fact]
    public void Get_ready_shows_hours_and_minutes_when_leaving_is_more_than_an_hour_away()
    {
        var text = ReminderMessages.Format(ReminderStage.GetReady, Info(), Local(26, 6, 47));

        Assert.Contains("(in 1 h 28 min)", text);
    }

    [Fact]
    public void Get_ready_has_no_route_steps_and_no_fallback()
    {
        var info = WithFallback(Info(), "Stokłosy", 8, 41, Local(26, 9, 14));

        var text = ReminderMessages.Format(ReminderStage.GetReady, info, Local(26, 7, 24));

        Assert.DoesNotContain("•", text);
        Assert.DoesNotContain("If you miss it", text);
    }

    // --- chained journeys ---

    private static LeaveInfo Chained() => Info() with { OriginName = "Uni", Chain = new LeaveChain("Lecture", Local(26, 8, 10)) };

    [Fact]
    public void A_chained_reminder_says_which_event_you_are_coming_from()
    {
        var text = ReminderMessages.Format(ReminderStage.LeaveNow, Chained(), Local(26, 8, 15));

        Assert.StartsWith(
            "Leave now: Lecture\n" +
            "Be at PJATK by 10:05.\n" +
            "From Uni, after Lecture (ends 08:10).\n" +
            "\n" +
            "• Walk 9 min to Stokłosy", text);
    }

    [Fact]
    public void An_unchained_reminder_is_unchanged()
    {
        var text = ReminderMessages.Format(ReminderStage.LeaveNow, Info(), Local(26, 8, 15));

        Assert.DoesNotContain("after", text);
    }

    [Fact]
    public void The_schedule_line_mentions_the_previous_event_when_chained()
    {
        var evt = new EventForPlanning(Guid.NewGuid(), "Lecture", Local(26, 10, 15), "Europe/Warsaw", 10, new PlaceInfo(Guid.NewGuid(), "PJATK", 0, 0));

        var line = ReminderMessages.FormatEventLine(evt, Chained());

        Assert.Contains("Leave at 08:15\nFrom Uni, after Lecture (ends 08:10)\n\n", line);
    }
}
