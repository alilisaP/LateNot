using LateNot.Live.Contracts;
using LateNot.Notifications.Domain;
using LateNot.Planning.Contracts;
using LateNot.Schedule.Contracts;
using NodaTime;

namespace LateNot.Notifications.Tests;

public class TelegramTextTests
{
    private static string Squash(string s) => new(s.Where(c => !char.IsWhiteSpace(c)).ToArray());

    [Fact]
    public void Short_text_is_one_part_unchanged()
        => Assert.Equal(["hello\n\nworld"], TelegramText.Split("hello\n\nworld"));

    [Fact]
    public void Empty_or_blank_text_has_no_parts()
    {
        Assert.Empty(TelegramText.Split(""));
        Assert.Empty(TelegramText.Split(" \n\n "));
    }

    [Fact]
    public void Text_exactly_at_the_limit_is_one_part()
        => Assert.Single(TelegramText.Split(new string('a', 4000)));

    [Fact]
    public void Paragraphs_are_kept_whole_and_packed_into_parts()
    {
        var text = string.Join("\n\n", Enumerable.Range(1, 3).Select(i => new string((char)('a' + i), 1500)));

        var parts = TelegramText.Split(text, 4000);

        Assert.Equal(2, parts.Count);
        Assert.Equal(new string('b', 1500) + "\n\n" + new string('c', 1500), parts[0]);
        Assert.Equal(new string('d', 1500), parts[1]);
    }

    [Fact]
    public void A_paragraph_that_is_too_long_is_cut_between_lines()
    {
        var text = string.Join("\n", Enumerable.Range(1, 10).Select(i => $"line {i} " + new string('x', 90)));

        var parts = TelegramText.Split(text, 300);

        Assert.All(parts, p => Assert.InRange(p.Length, 1, 300));
        Assert.All(parts, p => Assert.All(p.Split('\n'), l => Assert.StartsWith("line ", l))); // never mid-line
        Assert.Equal(Squash(text), Squash(string.Concat(parts)));
    }

    [Fact]
    public void One_endless_line_is_cut_at_spaces_when_there_are_some()
    {
        var text = string.Join(' ', Enumerable.Repeat("słowo", 200)); // 1199 characters

        var parts = TelegramText.Split(text, 100);

        Assert.All(parts, p => Assert.InRange(p.Length, 1, 100));
        Assert.All(parts, p => Assert.All(p.Split(' '), w => Assert.Equal("słowo", w))); // no word is broken
    }

    [Fact]
    public void A_single_word_longer_than_the_limit_is_cut_exactly_at_the_limit()
    {
        var parts = TelegramText.Split(new string('z', 250), 100);

        Assert.Equal([100, 100, 50], parts.Select(p => p.Length));
    }

    [Fact]
    public void Nothing_is_lost_in_a_realistic_long_text()
    {
        var paragraphs = Enumerable.Range(1, 40).Select(i =>
            $"### Zmiany trasowe {i}\n" + string.Join(' ', Enumerable.Repeat("Autobusy linii 240 zostają skierowane na trasę objazdową", 6)));
        var text = string.Join("\n\n", paragraphs);

        var parts = TelegramText.Split(text);

        Assert.True(parts.Count > 1);
        Assert.All(parts, p => Assert.InRange(p.Length, 1, TelegramText.SafeLimit));
        Assert.Equal(Squash(text), Squash(string.Concat(parts)));
    }

    [Fact]
    public void Whitespace_around_the_parts_is_trimmed()
    {
        var parts = TelegramText.Split("  " + new string('a', 120) + "\n\n\n\n" + new string('b', 120) + "  ", 150);

        Assert.Equal([new string('a', 120), new string('b', 120)], parts);
    }

    [Fact]
    public void A_limit_below_one_is_rejected()
        => Assert.Throws<ArgumentOutOfRangeException>(() => TelegramText.Split("x", 0));
}

public class LocationAndAlertMessagesTests
{
    private static readonly Instant Eight = ReminderMessagesTests.Local(26, 8, 0);

    private static readonly EventForPlanning Lecture = new(Guid.NewGuid(), "Lecture", ReminderMessagesTests.Local(26, 10, 15), "Europe/Warsaw", 10,
        new PlaceInfo(Guid.NewGuid(), "PJATK", 52.2, 21.0));

    [Fact]
    public void From_a_location_with_time_to_spare_says_when_to_leave()
    {
        var text = ReminderMessages.FormatFromLocation(Lecture, new PlanStatus(ReminderMessagesTests.Info(), null), Eight);

        Assert.Equal(
            "From your location: Lecture\n" +
            "Leave in 15 min (at 08:15). Be at PJATK by 10:05.\n" +
            "\n" +
            "• Walk 9 min to Stokłosy\n" +
            "• Metro M1 towards Młociny, departs 08:31\n" +
            "• Get off at Politechnika (08:51)\n" +
            "• Walk 13 min to PJATK\n" +
            "• Arrive 09:04",
            text);
    }

    [Theory]
    [InlineData(15)]   // exactly at the leave time
    [InlineData(40)]   // already past it (the plan cannot start earlier than now, so it is "now")
    public void From_a_location_at_or_after_the_leave_time_says_leave_now(int minutesAfterEight)
    {
        var text = ReminderMessages.FormatFromLocation(Lecture, new PlanStatus(ReminderMessagesTests.Info(), null), Eight + Duration.FromMinutes(minutesAfterEight));

        Assert.StartsWith("From your location: Lecture\nLeave now. Be at PJATK by 10:05.", text);
    }

    [Fact]
    public void The_fallback_is_shown_when_there_is_one()
    {
        var info = ReminderMessagesTests.Info();
        var ride = info.Steps.First(s => !s.IsWalk);
        var withFallback = info with { Fallback = new LeaveFallback(ride with { Start = ride.Start + Duration.FromMinutes(10) }, info.ArrivesAt + Duration.FromMinutes(10)) };

        var text = ReminderMessages.FormatFromLocation(Lecture, new PlanStatus(withFallback, null), Eight);

        Assert.EndsWith("If you miss it: Metro M1 at 08:41, arrive 09:14 (still on time)", text);
    }

    [Fact]
    public void A_late_plan_says_how_late_and_to_go_now()
    {
        var late = ReminderMessagesTests.Info() with { ArrivesAt = ReminderMessagesTests.Local(26, 10, 12) };

        var text = ReminderMessages.FormatFromLocation(Lecture, new PlanStatus(null, late), Eight);

        Assert.StartsWith(
            "From your location you will be late for Lecture.\n" +
            "The best journey arrives 10:12, 7 min after 10:05. Leave now.\n\n• Walk 9 min to Stokłosy", text);
    }

    [Fact]
    public void Nothing_from_the_location_is_said_plainly()
        => Assert.Equal("Lecture: no journey from your location gets you there in time.",
            ReminderMessages.FormatFromLocation(Lecture, PlanStatus.Nothing, Eight));

    private static LineAlert Alert(string id, string header, string? description, params string[] lines) => new(id, header, description, lines, "Other");

    [Fact]
    public void Alert_details_show_the_full_text_tidied_under_each_title()
    {
        var alert = Alert("A/1", "Remont torowiska", "Pierwsza linia.  \r\nDruga linia.\r\n\r\n\r\n\r\nNowy akapit.\r\n", "M1");

        var text = ReminderMessages.FormatAlertDetails([alert], [ReminderMessagesTests.Info()], 8);

        Assert.Equal(
            "Service notice on the lines of your next trips (Metro M1):\n" +
            "\n" +
            "• Metro M1: Remont torowiska\n" +
            "Pierwsza linia.\n" +
            "Druga linia.\n" +
            "\n" +
            "Nowy akapit.",
            text);
    }

    [Fact]
    public void Several_alerts_each_get_their_own_block_and_the_rest_are_counted()
    {
        var alerts = Enumerable.Range(1, 10).Select(i => Alert($"A/{i}", $"Tytuł {i}", $"Opis {i}", "M1")).ToList();

        var text = ReminderMessages.FormatAlertDetails(alerts, [ReminderMessagesTests.Info()], 8);

        Assert.StartsWith("Service notices on the lines of your next trips (Metro M1):", text);
        Assert.Contains("• Metro M1: Tytuł 8\nOpis 8", text);
        Assert.DoesNotContain("Tytuł 9", text);
        Assert.EndsWith("+2 more notices on your lines.", text);
    }

    [Fact]
    public void An_alert_without_a_text_shows_just_its_title()
    {
        var text = ReminderMessages.FormatAlertDetails([Alert("A/1", "Objazd", null, "M1")], [ReminderMessagesTests.Info()], 8);
        Assert.EndsWith("• Metro M1: Objazd", text);
    }

    [Fact]
    public void A_line_the_plans_do_not_name_is_shown_as_published()
    {
        var text = ReminderMessages.FormatAlertDetails([Alert("A/1", "Objazd", null, "N85")], [ReminderMessagesTests.Info()], 8);
        Assert.Contains("• N85: Objazd", text);
    }
}
