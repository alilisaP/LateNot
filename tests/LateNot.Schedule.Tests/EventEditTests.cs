using LateNot.Schedule.Domain;
using NodaTime;

namespace LateNot.Schedule.Tests;

/// <summary>Changing a whole event or series, and skipping single occurrences.</summary>
public class EventEditTests
{
    private static readonly DateTimeZone Warsaw = DateTimeZoneProviders.Tzdb["Europe/Warsaw"];
    private static readonly Guid Place = Guid.NewGuid();

    /// <summary>Warsaw local time on a given date, as an instant.</summary>
    private static Instant At(int y, int mo, int d, int h, int m = 0) =>
        new LocalDateTime(y, mo, d, h, m).InZoneLeniently(Warsaw).ToInstant();

    /// <summary>Midnight Warsaw time at the start of a date.</summary>
    private static Instant At(int y, int mo, int d) => At(y, mo, d, 0);

    /// <summary>A lecture every Monday 10:00-11:30 Warsaw time, from Monday 2026-10-05 (summer time; the clocks go back on 25 October).</summary>
    private static Event WeeklyMondays() =>
        new("Lecture", Place, At(2026, 10, 5, 10), At(2026, 10, 5, 11, 30), "Europe/Warsaw", recurrenceRule: "FREQ=WEEKLY;BYDAY=MO");

    private static IEnumerable<Instant> Starts(Event e, Instant from, Instant to) => e.OccurrencesBetween(from, to).Select(o => o.Start);

    [Fact]
    public void Update_changes_every_field()
    {
        var evt = WeeklyMondays();
        var otherPlace = Guid.NewGuid();

        evt.Update("  Seminar ", otherPlace, At(2026, 10, 5, 12), At(2026, 10, 5, 13), "Europe/Warsaw", 15, "bring laptop", "FREQ=DAILY");

        Assert.Equal("Seminar", evt.Title);
        Assert.Equal(otherPlace, evt.PlaceId);
        Assert.Equal(At(2026, 10, 5, 12), evt.StartUtc);
        Assert.Equal(At(2026, 10, 5, 13), evt.EndUtc);
        Assert.Equal(15, evt.ArriveEarlyMinutes);
        Assert.Equal("bring laptop", evt.Notes);
        Assert.Equal("FREQ=DAILY", evt.RecurrenceRule);
    }

    [Fact]
    public void Update_can_make_a_series_a_one_off_and_back()
    {
        var evt = WeeklyMondays();

        evt.Update("Lecture", Place, evt.StartUtc, evt.EndUtc, "Europe/Warsaw", 0, null, null);
        Assert.False(evt.IsRecurring);

        evt.Update("Lecture", Place, evt.StartUtc, evt.EndUtc, "Europe/Warsaw", 0, null, "RRULE:FREQ=WEEKLY");
        Assert.Equal("FREQ=WEEKLY", evt.RecurrenceRule);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void Update_rejects_a_blank_title_and_leaves_the_event_alone(string title)
    {
        var evt = WeeklyMondays();

        Assert.Throws<ArgumentException>(() => evt.Update(title, Place, evt.StartUtc, evt.EndUtc, "Europe/Warsaw", 0, null, evt.RecurrenceRule));
        Assert.Equal("Lecture", evt.Title);
    }

    [Fact]
    public void Skipped_dates_stay_skipped_when_only_the_title_changes()
    {
        var evt = WeeklyMondays();
        evt.ExcludeOccurrence(At(2026, 10, 12, 10));

        evt.Update("Renamed", Place, evt.StartUtc, evt.EndUtc, "Europe/Warsaw", 0, null, evt.RecurrenceRule);

        Assert.Equal([At(2026, 10, 12, 10)], evt.ExcludedStarts);
    }

    [Fact]
    public void Skipped_dates_move_with_the_time_of_day()
    {
        var evt = WeeklyMondays();
        evt.ExcludeOccurrence(At(2026, 10, 19, 10));

        evt.Update("Lecture", Place, At(2026, 10, 5, 11), At(2026, 10, 5, 12, 30), "Europe/Warsaw", 0, null, evt.RecurrenceRule);

        Assert.Equal([At(2026, 10, 19, 11)], evt.ExcludedStarts);
        Assert.DoesNotContain(At(2026, 10, 19, 11), Starts(evt, At(2026, 10, 1), At(2026, 10, 31)));
        Assert.Contains(At(2026, 10, 12, 11), Starts(evt, At(2026, 10, 1), At(2026, 10, 31)));
    }

    [Fact]
    public void A_skipped_date_after_the_clocks_change_moves_to_the_new_local_time_not_the_old_utc_time()
    {
        var evt = WeeklyMondays();
        evt.ExcludeOccurrence(At(2026, 11, 2, 10)); // winter time: 09:00 UTC

        evt.Update("Lecture", Place, At(2026, 10, 5, 11), At(2026, 10, 5, 12, 30), "Europe/Warsaw", 0, null, evt.RecurrenceRule);

        Assert.Equal([Instant.FromUtc(2026, 11, 2, 10, 0)], evt.ExcludedStarts); // 11:00 local in winter
    }

    [Fact]
    public void Skipped_dates_are_forgotten_when_the_repeat_rule_changes()
    {
        var evt = WeeklyMondays();
        evt.ExcludeOccurrence(At(2026, 10, 12, 10));

        evt.Update("Lecture", Place, evt.StartUtc, evt.EndUtc, "Europe/Warsaw", 0, null, "FREQ=DAILY");

        Assert.Empty(evt.ExcludedStarts);
    }

    [Fact]
    public void Skipped_dates_are_forgotten_when_the_first_date_moves()
    {
        var evt = WeeklyMondays();
        evt.ExcludeOccurrence(At(2026, 10, 12, 10));

        evt.Update("Lecture", Place, At(2026, 10, 6, 10), At(2026, 10, 6, 11, 30), "Europe/Warsaw", 0, null, "FREQ=WEEKLY;BYDAY=TU");

        Assert.Empty(evt.ExcludedStarts);
    }

    [Fact]
    public void Skipped_dates_are_forgotten_when_the_time_zone_changes()
    {
        var evt = WeeklyMondays();
        evt.ExcludeOccurrence(At(2026, 10, 12, 10));

        evt.Update("Lecture", Place, evt.StartUtc, evt.EndUtc, "Europe/London", 0, null, evt.RecurrenceRule);

        Assert.Empty(evt.ExcludedStarts);
    }

    [Fact]
    public void An_imported_event_cannot_be_updated_here()
    {
        var imported = Event.Import(Guid.NewGuid(), "uid-1", "Class", Place, At(2026, 10, 5, 10), At(2026, 10, 5, 11), "Europe/Warsaw", null, []);

        Assert.Throws<InvalidOperationException>(() =>
            imported.Update("Changed", Place, imported.StartUtc, imported.EndUtc, "Europe/Warsaw", 0, null, null));
        Assert.Equal("Class", imported.Title);
    }

    [Fact]
    public void ExcludeOccurrence_removes_exactly_that_date()
    {
        var evt = WeeklyMondays();

        evt.ExcludeOccurrence(At(2026, 10, 12, 10));

        var starts = Starts(evt, At(2026, 10, 1), At(2026, 11, 1)).ToList();
        Assert.Equal([At(2026, 10, 5, 10), At(2026, 10, 19, 10), At(2026, 10, 26, 10)], starts);
    }

    [Fact]
    public void Skipping_the_same_date_twice_is_harmless()
    {
        var evt = WeeklyMondays();

        evt.ExcludeOccurrence(At(2026, 10, 12, 10));
        evt.ExcludeOccurrence(At(2026, 10, 12, 10));

        Assert.Single(evt.ExcludedStarts);
    }

    [Fact]
    public void The_first_occurrence_can_be_skipped_too()
    {
        var evt = WeeklyMondays();
        evt.ExcludeOccurrence(At(2026, 10, 5, 10));
        Assert.Equal(At(2026, 10, 12, 10), Starts(evt, At(2026, 10, 1), At(2026, 11, 1)).First());
    }

    [Theory]
    [InlineData(2026, 10, 13, 10, 0)]  // a Tuesday
    [InlineData(2026, 10, 12, 10, 1)]  // right day, a minute off
    [InlineData(2026, 10, 12, 11, 0)]  // right day, wrong hour
    [InlineData(2026, 9, 28, 10, 0)]   // before the series begins
    public void ExcludeOccurrence_rejects_a_time_that_is_not_an_occurrence(int y, int mo, int d, int h, int m)
        => Assert.Throws<ArgumentException>(() => WeeklyMondays().ExcludeOccurrence(At(y, mo, d, h, m)));

    [Fact]
    public void A_one_off_event_has_no_occurrences_to_skip()
    {
        var oneOff = new Event("Dentist", Place, At(2026, 10, 5, 10), At(2026, 10, 5, 11), "Europe/Warsaw");
        Assert.Throws<InvalidOperationException>(() => oneOff.ExcludeOccurrence(oneOff.StartUtc));
    }
}
