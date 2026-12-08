using LateNot.Schedule.Domain;
using NodaTime;

namespace LateNot.Schedule.Tests;

public class IcsParserTests
{
    private const string Warsaw = "Europe/Warsaw";

    private static string Feed(params string[] events) =>
        "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//Test//EN\r\n" + string.Join("", events) + "END:VCALENDAR\r\n";

    private static string Event(params string[] lines) =>
        "BEGIN:VEVENT\r\n" + string.Join("\r\n", lines) + "\r\nEND:VEVENT\r\n";

    private static ParsedCalendar Parse(params string[] events) => IcsParser.Parse(Feed(events), Warsaw);

    [Fact]
    public void A_utc_event_keeps_its_instant_and_is_shown_in_the_default_zone()
    {
        var result = Parse(Event(
            "UID:a@x", "SUMMARY:Dentist", "DTSTART:20261201T170000Z", "DTEND:20261201T180000Z",
            @"LOCATION:Marszałkowska 10\, 00-001 Warszawa"));

        var e = Assert.Single(result.Entries);
        Assert.Equal("a@x", e.ExternalId);
        Assert.Equal("Dentist", e.Title);
        Assert.Equal(Instant.FromUtc(2026, 12, 1, 17, 0), e.Start);
        Assert.Equal(Instant.FromUtc(2026, 12, 1, 18, 0), e.End);
        Assert.Equal(Warsaw, e.TimeZoneId);
        Assert.Equal("Marszałkowska 10, 00-001 Warszawa", e.Location);   // the escaped comma is unescaped
        Assert.Null(e.RecurrenceRule);
    }

    [Fact]
    public void A_time_with_a_tzid_is_read_on_that_zones_wall_clock()
    {
        var result = IcsParser.Parse(Feed(Event(
            "UID:a@x", "SUMMARY:Call", "DTSTART;TZID=America/New_York:20261201T090000", "DTEND;TZID=America/New_York:20261201T100000",
            "LOCATION:Office")), Warsaw);

        var e = Assert.Single(result.Entries);
        Assert.Equal(Instant.FromUtc(2026, 12, 1, 14, 0), e.Start);   // 09:00 EST
        Assert.Equal("America/New_York", e.TimeZoneId);
    }

    [Fact]
    public void A_windows_zone_name_is_mapped_to_its_iana_zone()
    {
        var result = Parse(Event(
            "UID:a@x", "SUMMARY:Lecture", "DTSTART;TZID=W. Europe Standard Time:20261201T100000",
            "DTEND;TZID=W. Europe Standard Time:20261201T113000", "LOCATION:PJATK"));

        var e = Assert.Single(result.Entries);
        Assert.Equal(Instant.FromUtc(2026, 12, 1, 9, 0), e.Start);
        // .NET maps "W. Europe Standard Time" to a Central European IANA zone (Europe/Berlin); the event is not shown in UTC.
        Assert.NotEqual("UTC", e.TimeZoneId);
        Assert.Equal(TimeSpan.FromHours(1), DateTimeZoneProviders.Tzdb[e.TimeZoneId].GetUtcOffset(e.Start).ToTimeSpan());
    }

    [Fact]
    public void A_floating_time_is_read_in_the_default_zone()
    {
        var result = Parse(Event("UID:a@x", "SUMMARY:Gym", "DTSTART:20260701T180000", "DTEND:20260701T190000", "LOCATION:Gym"));

        Assert.Equal(Instant.FromUtc(2026, 7, 1, 16, 0), Assert.Single(result.Entries).Start);   // 18:00 CEST
    }

    [Fact]
    public void A_missing_end_means_one_hour_and_a_duration_is_honoured()
    {
        var result = Parse(
            Event("UID:a@x", "SUMMARY:A", "DTSTART:20261201T100000Z", "LOCATION:X"),
            Event("UID:b@x", "SUMMARY:B", "DTSTART:20261201T100000Z", "DURATION:PT90M", "LOCATION:X"));

        Assert.Equal(Duration.FromHours(1), result.Entries[0].End - result.Entries[0].Start);
        Assert.Equal(Duration.FromMinutes(90), result.Entries[1].End - result.Entries[1].Start);
    }

    [Fact]
    public void A_recurrence_rule_is_kept_and_exdates_become_excluded_starts()
    {
        var result = IcsParser.Parse(Feed(Event(
            "UID:a@x", "SUMMARY:Lecture", "DTSTART;TZID=Europe/Warsaw:20261123T080000", "DTEND;TZID=Europe/Warsaw:20261123T093000",
            "RRULE:FREQ=WEEKLY;BYDAY=MO", "EXDATE;TZID=Europe/Warsaw:20261130T080000", "LOCATION:PJATK")), "UTC");

        var e = Assert.Single(result.Entries);
        Assert.Equal("FREQ=WEEKLY;BYDAY=MO", e.RecurrenceRule);
        Assert.Equal([Instant.FromUtc(2026, 11, 30, 7, 0)], e.ExcludedStarts);
        Assert.Equal(Warsaw, e.TimeZoneId);
    }

    [Fact]
    public void A_moved_occurrence_becomes_its_own_entry_and_its_slot_is_excluded_from_the_series()
    {
        var result = Parse(
            Event("UID:a@x", "SUMMARY:Lecture", "DTSTART;TZID=Europe/Warsaw:20261123T080000", "DTEND;TZID=Europe/Warsaw:20261123T093000",
                "RRULE:FREQ=WEEKLY;BYDAY=MO", "LOCATION:Room 1"),
            Event("UID:a@x", "RECURRENCE-ID;TZID=Europe/Warsaw:20261130T080000", "SUMMARY:Lecture (moved)",
                "DTSTART;TZID=Europe/Warsaw:20261201T100000", "DTEND;TZID=Europe/Warsaw:20261201T113000", "LOCATION:Room 2"));

        var series = result.Entries.Single(e => e.RecurrenceRule is not null);
        var moved = result.Entries.Single(e => e.RecurrenceRule is null);

        Assert.Equal([Instant.FromUtc(2026, 11, 30, 7, 0)], series.ExcludedStarts);
        Assert.Equal("Lecture (moved)", moved.Title);
        Assert.Equal(Instant.FromUtc(2026, 12, 1, 9, 0), moved.Start);
        Assert.Equal("Room 2", moved.Location);
        Assert.Equal($"a@x#{Instant.FromUtc(2026, 11, 30, 7, 0).ToUnixTimeSeconds()}", moved.ExternalId);
    }

    [Fact]
    public void A_cancelled_moved_occurrence_only_removes_the_slot()
    {
        var result = Parse(
            Event("UID:a@x", "SUMMARY:Lecture", "DTSTART;TZID=Europe/Warsaw:20261123T080000", "DTEND;TZID=Europe/Warsaw:20261123T093000",
                "RRULE:FREQ=WEEKLY", "LOCATION:Room 1"),
            Event("UID:a@x", "RECURRENCE-ID;TZID=Europe/Warsaw:20261130T080000", "STATUS:CANCELLED", "SUMMARY:Lecture",
                "DTSTART;TZID=Europe/Warsaw:20261130T080000", "DTEND;TZID=Europe/Warsaw:20261130T093000"));

        var only = Assert.Single(result.Entries);
        Assert.Single(only.ExcludedStarts);
        Assert.Equal(1, result.CancelledSkipped);
    }

    [Fact]
    public void All_day_and_cancelled_events_are_left_out_and_counted()
    {
        var result = Parse(
            Event("UID:a@x", "SUMMARY:Holiday", "DTSTART;VALUE=DATE:20261224", "DTEND;VALUE=DATE:20261225", "LOCATION:Home"),
            Event("UID:b@x", "SUMMARY:Called off", "STATUS:CANCELLED", "DTSTART:20261201T100000Z", "DTEND:20261201T110000Z", "LOCATION:X"),
            Event("UID:c@x", "SUMMARY:Real", "DTSTART:20261201T120000Z", "DTEND:20261201T130000Z", "LOCATION:X"));

        Assert.Equal("Real", Assert.Single(result.Entries).Title);
        Assert.Equal(1, result.AllDaySkipped);
        Assert.Equal(1, result.CancelledSkipped);
    }

    [Fact]
    public void Events_without_a_location_are_still_parsed_with_a_null_location()
    {
        var result = Parse(Event("UID:a@x", "SUMMARY:Think", "DTSTART:20261201T100000Z", "DTEND:20261201T110000Z"));

        Assert.Null(Assert.Single(result.Entries).Location);
    }

    [Fact]
    public void A_rule_the_app_does_not_support_turns_the_event_into_a_single_one()
    {
        var result = Parse(Event("UID:a@x", "SUMMARY:Ping", "DTSTART:20261201T100000Z", "DTEND:20261201T101000Z", "RRULE:FREQ=HOURLY", "LOCATION:X"));

        Assert.Null(Assert.Single(result.Entries).RecurrenceRule);
    }

    [Fact]
    public void An_empty_calendar_is_valid_and_has_no_entries()
    {
        Assert.Empty(Parse().Entries);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<html><body>Please sign in</body></html>")]
    [InlineData("just some text")]
    public void Something_that_is_not_a_calendar_is_rejected(string text)
    {
        Assert.Throws<InvalidCalendarException>(() => IcsParser.Parse(text, Warsaw));
    }

    [Fact]
    public void An_unknown_default_zone_is_rejected()
    {
        Assert.Throws<ArgumentException>(() => IcsParser.Parse(Feed(), "Mars/Olympus"));
    }
}
