using Ical.Net;
using Ical.Net.CalendarComponents;
using Ical.Net.DataTypes;
using NodaTime;
using NodaTime.TimeZones;
using Duration = NodaTime.Duration;

namespace LateNot.Schedule.Domain;

public sealed record Occurrence(Instant Start, Instant End);

/// <summary>
/// Expands an RRULE on the event's local wall clock (a 06:00 event stays 06:00 across DST). A nonexistent local time moves
/// forward by the gap; an ambiguous one uses the first. Duration is elapsed time; excluded starts are left out.
/// </summary>
public static class OccurrenceExpander
{
    /// <summary>Cap for open-ended rules.</summary>
    public const int MaxOccurrences = 1000;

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

        // Local times can map up to a day away from UTC, so search a day either side.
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

    /// <summary>Null when the rule is usable, otherwise what is wrong with it.</summary>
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
