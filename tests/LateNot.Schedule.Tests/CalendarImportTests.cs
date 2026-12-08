using LateNot.Schedule.Domain;
using LateNot.Schedule.Infrastructure.Calendars;
using NodaTime;

namespace LateNot.Schedule.Tests;

public class CalendarUrlTests
{
    [Theory]
    [InlineData("https://calendar.google.com/calendar/ical/abc%40gmail.com/private-123/basic.ics")]
    [InlineData("webcal://p01-caldav.icloud.com/published/2/abc")]
    [InlineData("  https://outlook.office365.com/owa/calendar/x/y/calendar.ics  ")]
    public void Public_https_and_webcal_addresses_are_accepted(string text)
    {
        Assert.True(CalendarUrl.TryNormalize(text, out var uri, out _));
        Assert.Equal("https", uri.Scheme);
    }

    [Fact]
    public void Webcal_is_turned_into_https()
    {
        CalendarUrl.TryNormalize("webcal://example.com/a.ics", out var uri, out _);

        Assert.Equal("https://example.com/a.ics", uri.AbsoluteUri);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not a url")]
    [InlineData("http://example.com/a.ics")]
    [InlineData("ftp://example.com/a.ics")]
    [InlineData("file:///etc/passwd")]
    [InlineData("https://user:pass@example.com/a.ics")]
    public void Unusable_addresses_are_refused(string? text)
    {
        Assert.False(CalendarUrl.TryNormalize(text, out _, out var error));
        Assert.NotEmpty(error);
    }

    [Theory]
    [InlineData("https://localhost/a.ics")]
    [InlineData("https://127.0.0.1/a.ics")]
    [InlineData("https://10.1.2.3/a.ics")]
    [InlineData("https://172.16.0.1/a.ics")]
    [InlineData("https://172.31.255.255/a.ics")]
    [InlineData("https://192.168.1.10/a.ics")]
    [InlineData("https://169.254.169.254/latest/meta-data")]
    [InlineData("https://[::1]/a.ics")]
    [InlineData("https://[fd00::1]/a.ics")]
    [InlineData("https://[::ffff:10.0.0.1]/a.ics")]
    [InlineData("https://nas.local/a.ics")]
    [InlineData("https://router/a.ics")]
    public void Addresses_that_point_at_the_local_machine_or_network_are_refused(string text)
    {
        Assert.False(CalendarUrl.TryNormalize(text, out _, out var error));
        Assert.Contains("public", error);
    }

    [Theory]
    [InlineData("https://172.15.0.1/a.ics")]
    [InlineData("https://172.32.0.1/a.ics")]
    [InlineData("https://8.8.8.8/a.ics")]
    public void Public_addresses_next_to_private_ranges_are_accepted(string text)
        => Assert.True(CalendarUrl.TryNormalize(text, out _, out _));

    [Fact]
    public void The_mask_shows_only_the_host()
    {
        var masked = CalendarUrl.Mask("https://calendar.google.com/calendar/ical/me%40x.com/private-SECRET/basic.ics");

        Assert.Equal("calendar.google.com/…", masked);
        Assert.DoesNotContain("SECRET", masked);
    }
}

public class ImportedEventTests
{
    private static readonly Instant Start = Instant.FromUtc(2026, 12, 7, 7, 0);
    private static readonly Instant End = Start + Duration.FromMinutes(90);
    private static readonly Guid Source = Guid.NewGuid();

    private static Event Imported(string? rule = null, params Instant[] excluded) =>
        Event.Import(Source, "uid-1", "Lecture", Guid.NewGuid(), Start, End, "Europe/Warsaw", rule, excluded);

    [Fact]
    public void An_imported_event_remembers_its_feed_and_id()
    {
        var e = Imported();

        Assert.True(e.IsImported);
        Assert.Equal(Source, e.SourceId);
        Assert.Equal("uid-1", e.ExternalId);
    }

    [Fact]
    public void A_manual_event_is_not_imported()
        => Assert.False(new Event("x", Guid.NewGuid(), Start, End, "Europe/Warsaw").IsImported);

    [Fact]
    public void Updating_with_identical_data_reports_no_change()
    {
        var e = Imported("FREQ=WEEKLY", Start + Duration.FromDays(7));

        var changed = e.UpdateFromImport("Lecture", e.PlaceId, Start, End, "Europe/Warsaw", "FREQ=WEEKLY", [Start + Duration.FromDays(7)]);

        Assert.False(changed);
    }

    [Fact]
    public void Updating_applies_every_changed_field_and_reports_it()
    {
        var e = Imported();
        var newPlace = Guid.NewGuid();

        var changed = e.UpdateFromImport(" Seminar ", newPlace, Start + Duration.FromHours(1), End + Duration.FromHours(2),
            "Europe/London", "RRULE:FREQ=DAILY", [Start + Duration.FromDays(1)]);

        Assert.True(changed);
        Assert.Equal("Seminar", e.Title);
        Assert.Equal(newPlace, e.PlaceId);
        Assert.Equal(Start + Duration.FromHours(1), e.StartUtc);
        Assert.Equal("Europe/London", e.TimeZoneId);
        Assert.Equal("FREQ=DAILY", e.RecurrenceRule);
        Assert.Equal([Start + Duration.FromDays(1)], e.ExcludedStarts);
    }

    [Fact]
    public void Detaching_turns_an_imported_event_into_an_ordinary_one()
    {
        var e = Imported();
        e.DetachFromSource();

        Assert.False(e.IsImported);
        Assert.Null(e.ExternalId);
    }

    [Fact]
    public void Excluded_occurrences_do_not_happen()
    {
        var monday2 = Start + Duration.FromDays(7);
        var e = Imported("FREQ=WEEKLY", monday2);

        var starts = e.OccurrencesBetween(Start, Start + Duration.FromDays(22)).Select(o => o.Start);

        Assert.Equal([Start, Start + Duration.FromDays(14), Start + Duration.FromDays(21)], starts);
    }

    [Fact]
    public void An_excluded_start_that_matches_nothing_is_harmless()
    {
        var e = Imported("FREQ=DAILY", Start + Duration.FromMinutes(5));

        Assert.Equal(3, e.OccurrencesBetween(Start, Start + Duration.FromDays(3)).Count);
    }
}

public class LocationResolverTests
{
    [Fact]
    public void A_venue_name_is_dropped_on_the_second_attempt()
    {
        var candidates = LocationResolver.Candidates("Warsaw IT School, Twarda 18, 00-105 Warszawa").ToList();

        Assert.Equal(["Warsaw IT School, Twarda 18, 00-105 Warszawa", "Twarda 18, 00-105 Warszawa"], candidates);
    }

    [Theory]
    [InlineData("Twarda 18")]
    [InlineData("Home,")]
    public void A_location_with_nothing_to_drop_is_tried_once(string text)
        => Assert.Single(LocationResolver.Candidates(text));

    [Fact]
    public void Unknown_locations_are_remembered_for_a_day_only()
    {
        var time = new ManualTime(new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero));
        var cache = new UnknownLocationCache(time);

        cache.MarkMissing("Nowhere 1");
        Assert.True(cache.IsKnownMissing("Nowhere 1"));
        Assert.False(cache.IsKnownMissing("Elsewhere 2"));

        time.Now = time.Now.AddHours(23);
        Assert.True(cache.IsKnownMissing("Nowhere 1"));
        time.Now = time.Now.AddHours(2);
        Assert.False(cache.IsKnownMissing("Nowhere 1"));
    }

    private sealed class ManualTime(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
