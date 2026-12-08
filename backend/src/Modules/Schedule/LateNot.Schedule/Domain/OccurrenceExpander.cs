using Ical.Net;
using Ical.Net.CalendarComponents;
using Ical.Net.DataTypes;
using NodaTime;
using NodaTime.TimeZones;
using Duration = NodaTime.Duration;

namespace LateNot.Schedule.Domain;

/// <summary>One concrete instance of an event (a one-off event has exactly one).</summary>
public sealed record Occurrence(Instant Start, Instant End);

/// <summary>
/// Expands an iCalendar RRULE into concrete occurrences.
/// The rule is evaluated on the event's local wall clock (a 06:00 lesson stays at 06:00 across daylight-saving
/// changes), and each local time is then resolved to an instant with NodaTime. A local time that does not exist
/// (spring-forward gap) moves forward by the gap; one that happens twice (autumn overlap) uses the first.
/// The duration is kept as elapsed time of the first occurrence. Occurrences whose start is in
/// <c>excludedStarts</c> (cancelled or moved elsewhere) are left out.
/// </summary>
public static class OccurrenceExpander
{
    /// <summary>Safety net for open-ended rules (e.g. a daily rule asked for a decade).</summary>
    public const int MaxOccurrences = 1000;

    /// <summary>Occurrences that start in [<paramref name="from"/>, <paramref name="to"/>), in order.</summary>
    public static IReadOnlyList<Occurrence> Expand(
        Instant firstStart, Instant firstEnd, string timeZoneId, string? recurrenceRule, Instant from, Instant to,
        IReadOnlyCollection<Instant>? excludedStarts = null)
    {
        if (to <= from) return [];

        if (string.IsNullOrWhiteSpace(recurrenceRule))
            return firstStart >= from && firstStart < to ? [new Occurrence(firstStart, firstEnd)] : [];

        var zone = DateTimeZoneProviders.Tzdb[timeZoneId];
        var duration = firstEnd - firstStart;
        var firstLocal = firstStart.InZone(zone).LocalDateTime;

        var calendarEvent = new CalendarEvent
        {
            DtStart = ToCalDateTime(firstLocal),
            RecurrenceRule = new RecurrencePattern(recurrenceRule),
        };

        // Search a day either side of the window: local wall-clock times can map up to a day away from UTC.
        var searchFrom = (from - Duration.FromDays(1)).InZone(zone).LocalDateTime;
        var searchTo = (to + Duration.FromDays(1)).InZone(zone).LocalDateTime;

        var result = new List<Occurrence>();
        foreach (var occurrence in calendarEvent.GetOccurrences(ToCalDateTime(searchFrom)))
        {
            var local = ToLocalDateTime(occurrence.Period.StartTime);
            if (local >= searchTo || result.Count >= MaxOccurrences) break;

            var start = zone.ResolveLocal(local, Resolvers.LenientResolver).ToInstant();
            if (excludedStarts is { Count: > 0 } && excludedStarts.Contains(start)) continue;
            if (start < from) continue;
            if (start >= to) break;
            result.Add(new Occurrence(start, start + duration));
        }
        return result;
    }

    /// <summary>Null when the rule is usable, otherwise a message saying what is wrong with it.</summary>
    public static string? Validate(string recurrenceRule)
    {
        if (string.IsNullOrWhiteSpace(recurrenceRule)) return "Recurrence rule must not be empty.";
        try
        {
            var pattern = new RecurrencePattern(recurrenceRule);
            if (pattern.Frequency is FrequencyType.Secondly or FrequencyType.Minutely or FrequencyType.Hourly)
                return "Recurrence must be daily or less frequent.";
            return null;
        }
        catch (Exception e)
        {
            return $"Invalid recurrence rule: {e.Message}";
        }
    }

    private static CalDateTime ToCalDateTime(LocalDateTime l) =>
        new(l.Year, l.Month, l.Day, l.Hour, l.Minute, l.Second);

    private static LocalDateTime ToLocalDateTime(CalDateTime c) =>
        new(c.Year, c.Month, c.Day, c.Hour, c.Minute, c.Second);
}
