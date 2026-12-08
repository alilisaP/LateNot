using LateNot.Schedule.Domain;
using NodaTime;

namespace LateNot.Schedule.Tests;

public class OccurrenceExpanderTests
{
    private const string Warsaw = "Europe/Warsaw";
    private static readonly DateTimeZone Zone = DateTimeZoneProviders.Tzdb[Warsaw];

    private static Instant Local(int y, int m, int d, int h, int min) =>
        Zone.AtStrictly(new LocalDateTime(y, m, d, h, min)).ToInstant();

    private static LocalDateTime InWarsaw(Instant i) => i.InZone(Zone).LocalDateTime;

    private static IReadOnlyList<Occurrence> Expand(Instant start, string? rule, Instant from, Instant to, int minutes = 90) =>
        OccurrenceExpander.Expand(start, start + Duration.FromMinutes(minutes), Warsaw, rule, from, to);

    [Fact]
    public void A_one_off_event_is_a_single_occurrence_inside_the_window()
    {
        var start = Local(2026, 11, 24, 9, 15);

        var inside = Expand(start, null, start - Duration.FromHours(1), start + Duration.FromHours(1));
        var outside = Expand(start, null, start + Duration.FromHours(1), start + Duration.FromHours(5));

        Assert.Equal(start, Assert.Single(inside).Start);
        Assert.Empty(outside);
    }

    [Fact]
    public void Window_end_is_exclusive_and_start_is_inclusive()
    {
        var start = Local(2026, 11, 24, 9, 15);

        Assert.Single(Expand(start, null, start, start + Duration.FromMinutes(1)));
        Assert.Empty(Expand(start, null, start - Duration.FromHours(1), start));
    }

    [Fact]
    public void Weekly_rule_on_chosen_days_expands_in_order()
    {
        var start = Local(2026, 11, 23, 8, 0); // Monday

        var result = Expand(start, "FREQ=WEEKLY;BYDAY=MO,WE", start, Local(2026, 12, 8, 0, 0));

        Assert.Equal(
            [new LocalDate(2026, 11, 23), new LocalDate(2026, 11, 25), new LocalDate(2026, 11, 30), new LocalDate(2026, 12, 2), new LocalDate(2026, 12, 7)],
            result.Select(o => InWarsaw(o.Start).Date));
    }

    [Fact]
    public void Every_occurrence_keeps_the_duration_of_the_first()
    {
        var start = Local(2026, 11, 23, 8, 0);

        var result = Expand(start, "FREQ=DAILY", start, start + Duration.FromDays(3), minutes: 45);

        Assert.All(result, o => Assert.Equal(Duration.FromMinutes(45), o.End - o.Start));
    }

    [Fact]
    public void Window_in_the_middle_of_a_series_only_returns_occurrences_inside_it()
    {
        var start = Local(2026, 1, 5, 7, 0);

        var result = Expand(start, "FREQ=DAILY", Local(2026, 6, 10, 0, 0), Local(2026, 6, 13, 0, 0));

        Assert.Equal(3, result.Count);
        Assert.Equal(new LocalDate(2026, 6, 10), InWarsaw(result[0].Start).Date);
    }

    [Fact]
    public void Count_and_until_end_the_series()
    {
        var start = Local(2026, 11, 23, 8, 0);
        var wide = Local(2027, 11, 23, 0, 0);

        Assert.Equal(4, Expand(start, "FREQ=DAILY;COUNT=4", start, wide).Count);
        Assert.Equal(3, Expand(start, "FREQ=DAILY;UNTIL=20261125T235959", start, wide).Count);
    }

    [Fact]
    public void An_unbounded_rule_is_capped()
    {
        var start = Local(2026, 1, 1, 8, 0);

        var result = Expand(start, "FREQ=DAILY", start, start + Duration.FromDays(5000));

        Assert.Equal(OccurrenceExpander.MaxOccurrences, result.Count);
    }

    // --- daylight saving: Warsaw springs forward on 2027-03-28 and falls back on 2026-10-25 ---

    [Fact]
    public void A_morning_event_stays_at_the_same_local_time_across_spring_forward()
    {
        var start = Local(2027, 3, 26, 6, 0); // Friday, CET

        var result = Expand(start, "FREQ=DAILY;COUNT=4", start, start + Duration.FromDays(10));

        Assert.All(result, o => Assert.Equal(new LocalTime(6, 0), InWarsaw(o.Start).TimeOfDay));
        // Only 23 hours pass between Saturday 06:00 and Sunday 06:00 on the changeover day.
        Assert.Equal(Duration.FromHours(23), result[2].Start - result[1].Start);
    }

    [Fact]
    public void A_morning_event_stays_at_the_same_local_time_across_fall_back()
    {
        var start = Local(2026, 10, 23, 6, 0); // Friday, CEST

        var result = Expand(start, "FREQ=DAILY;COUNT=4", start, start + Duration.FromDays(10));

        Assert.All(result, o => Assert.Equal(new LocalTime(6, 0), InWarsaw(o.Start).TimeOfDay));
        Assert.Equal(Duration.FromHours(25), result[2].Start - result[1].Start);
    }

    [Fact]
    public void A_local_time_inside_the_spring_gap_moves_forward_instead_of_disappearing()
    {
        var start = Local(2027, 3, 21, 2, 30); // a Sunday; 02:30 does not exist on 2027-03-28

        var result = Expand(start, "FREQ=WEEKLY;COUNT=2", start, start + Duration.FromDays(14));

        Assert.Equal(2, result.Count);
        Assert.Equal(new LocalDateTime(2027, 3, 28, 3, 30), InWarsaw(result[1].Start));
    }

    [Fact]
    public void A_local_time_repeated_in_the_autumn_overlap_uses_the_first_one()
    {
        var start = Local(2026, 10, 18, 2, 30); // a Sunday; 02:30 happens twice on 2026-10-25

        var result = Expand(start, "FREQ=WEEKLY;COUNT=2", start, start + Duration.FromDays(14));

        Assert.Equal(Instant.FromUtc(2026, 10, 25, 0, 30), result[1].Start); // 02:30 CEST (UTC+2)
    }

    [Fact]
    public void A_late_evening_event_near_midnight_lands_on_the_right_local_day()
    {
        var start = Local(2026, 11, 23, 23, 30);

        // The window is expressed in UTC; 23:30 CET on the 24th is 22:30 UTC.
        var result = Expand(start, "FREQ=DAILY", Instant.FromUtc(2026, 11, 24, 22, 0), Instant.FromUtc(2026, 11, 24, 23, 0));

        Assert.Equal(new LocalDate(2026, 11, 24), InWarsaw(Assert.Single(result).Start).Date);
    }

    [Fact]
    public void An_event_whose_series_started_in_another_zone_is_evaluated_in_its_own_zone()
    {
        var london = DateTimeZoneProviders.Tzdb["Europe/London"];
        var start = london.AtStrictly(new LocalDateTime(2026, 3, 20, 9, 0)).ToInstant();

        var result = OccurrenceExpander.Expand(start, start + Duration.FromHours(1), "Europe/London",
            "FREQ=DAILY;COUNT=10", start, start + Duration.FromDays(30));

        Assert.All(result, o => Assert.Equal(new LocalTime(9, 0), o.Start.InZone(london).TimeOfDay));
    }

    // --- validation ---

    [Theory]
    [InlineData("FREQ=DAILY")]
    [InlineData("FREQ=WEEKLY;BYDAY=MO,TH")]
    [InlineData("FREQ=MONTHLY;BYMONTHDAY=1;COUNT=6")]
    public void Valid_rules_pass_validation(string rule) => Assert.Null(OccurrenceExpander.Validate(rule));

    [Theory]
    [InlineData("")]
    [InlineData("not a rule")]
    [InlineData("FREQ=FORTNIGHTLY")]
    [InlineData("FREQ=HOURLY")]
    [InlineData("FREQ=MINUTELY")]
    public void Invalid_or_too_frequent_rules_are_rejected(string rule) => Assert.NotNull(OccurrenceExpander.Validate(rule));
}
