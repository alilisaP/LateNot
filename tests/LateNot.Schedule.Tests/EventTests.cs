using LateNot.Schedule.Domain;
using NodaTime;

namespace LateNot.Schedule.Tests;

public class EventTests
{
    private static readonly Instant Start = Instant.FromUtc(2026, 3, 5, 9, 15);
    private static readonly Instant End = Start + Duration.FromMinutes(90);

    [Fact]
    public void Creates_event_with_trimmed_title()
    {
        var evt = new Event("  Lecture  ", Guid.NewGuid(), Start, End, "Europe/Warsaw", arriveEarlyMinutes: 10);

        Assert.Equal("Lecture", evt.Title);
        Assert.Equal(10, evt.ArriveEarlyMinutes);
        Assert.NotEqual(Guid.Empty, evt.Id);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Rejects_blank_title(string title)
        => Assert.Throws<ArgumentException>(() => new Event(title, Guid.NewGuid(), Start, End, "Europe/Warsaw"));

    [Fact]
    public void Rejects_end_before_or_equal_to_start()
    {
        Assert.Throws<ArgumentException>(() => new Event("x", Guid.NewGuid(), Start, Start, "Europe/Warsaw"));
        Assert.Throws<ArgumentException>(() => new Event("x", Guid.NewGuid(), End, Start, "Europe/Warsaw"));
    }

    [Fact]
    public void Rejects_unknown_time_zone()
        => Assert.Throws<ArgumentException>(() => new Event("x", Guid.NewGuid(), Start, End, "Mars/Olympus"));

    [Theory]
    [InlineData(-1)]
    [InlineData(241)]
    public void Rejects_out_of_range_arrive_early(int minutes)
        => Assert.Throws<ArgumentOutOfRangeException>(() => new Event("x", Guid.NewGuid(), Start, End, "Europe/Warsaw", minutes));

    [Fact]
    public void Recurrence_rule_is_normalised_and_exposes_occurrences()
    {
        var evt = new Event("Lecture", Guid.NewGuid(), Start, End, "Europe/Warsaw", recurrenceRule: " RRULE:FREQ=DAILY;COUNT=3 ");

        Assert.True(evt.IsRecurring);
        Assert.Equal("FREQ=DAILY;COUNT=3", evt.RecurrenceRule);
        Assert.Equal(3, evt.OccurrencesBetween(Start, Start + Duration.FromDays(30)).Count);
    }

    [Fact]
    public void A_plain_event_is_not_recurring_and_can_be_made_to_stop_recurring()
    {
        var evt = new Event("Lecture", Guid.NewGuid(), Start, End, "Europe/Warsaw", recurrenceRule: "FREQ=DAILY");
        evt.Recur(null);

        Assert.False(evt.IsRecurring);
        Assert.Single(evt.OccurrencesBetween(Start, Start + Duration.FromDays(30)));
    }

    [Fact]
    public void Rejects_an_invalid_recurrence_rule()
        => Assert.Throws<ArgumentException>(() => new Event("x", Guid.NewGuid(), Start, End, "Europe/Warsaw", recurrenceRule: "FREQ=HOURLY"));
}
