using Ical.Net;
using Ical.Net.CalendarComponents;
using Ical.Net.DataTypes;
using NodaTime;
using NodaTime.TimeZones;
using Duration = NodaTime.Duration;

namespace LateNot.Schedule.Domain;

/// <summary>One timed event from an iCalendar feed, ready to become an <see cref="Event"/>.</summary>
/// <param name="ExternalId">Stable id within the feed: the UID, plus the original start for a moved occurrence of a series.</param>
/// <param name="TimeZoneId">IANA zone to present the event in (and to evaluate its recurrence in).</param>
/// <param name="ExcludedStarts">Occurrences of a series that were cancelled (EXDATE) or moved elsewhere (RECURRENCE-ID).</param>
public sealed record CalendarEntry(
    string ExternalId,
    string Title,
    Instant Start,
    Instant End,
    string TimeZoneId,
    string? Location,
    string? RecurrenceRule,
    IReadOnlyList<Instant> ExcludedStarts);

public sealed record ParsedCalendar(IReadOnlyList<CalendarEntry> Entries, int AllDaySkipped, int CancelledSkipped);

public sealed class InvalidCalendarException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Reads an iCalendar (.ics) feed. All-day and cancelled events are left out (there is no time to arrive by).
/// A moved occurrence of a recurring event (RECURRENCE-ID) becomes its own entry and its original slot is excluded
/// from the series, so the series keeps working with the model's one-rule-per-event shape.
/// Times given in UTC or without a zone are shown in <c>defaultZoneId</c>; Windows zone names are mapped to IANA.
/// </summary>
public static class IcsParser
{
    public static readonly Duration DefaultLength = Duration.FromHours(1);

    public static ParsedCalendar Parse(string ics, string defaultZoneId)
    {
        var defaultZone = DateTimeZoneProviders.Tzdb.GetZoneOrNull(defaultZoneId)
            ?? throw new ArgumentException($"Unknown time zone '{defaultZoneId}'.", nameof(defaultZoneId));

        Calendar? calendar;
        try
        {
            calendar = Calendar.Load(ics);
        }
        catch (Exception e)
        {
            throw new InvalidCalendarException("The feed is not a valid iCalendar file.", e);
        }
        if (calendar is null) throw new InvalidCalendarException("The feed is not a valid iCalendar file.");

        var entries = new List<CalendarEntry>();
        var exclusions = new Dictionary<string, List<Instant>>();   // UID -> slots moved elsewhere
        int allDay = 0, cancelled = 0;

        var all = calendar.Events.Where(e => e.DtStart is not null && !string.IsNullOrEmpty(e.Uid)).ToList();

        // Moved occurrences first, so the series they belong to can drop the original slot.
        foreach (var e in all.Where(e => e.RecurrenceIdentifier is not null))
        {
            if (!e.DtStart!.HasTime) { allDay++; continue; }
            var original = Resolve(e.RecurrenceIdentifier!.StartTime, defaultZone, out _);
            if (!exclusions.TryGetValue(e.Uid!, out var list)) exclusions[e.Uid!] = list = [];
            list.Add(original);

            if (IsCancelled(e)) { cancelled++; continue; }
            entries.Add(ToEntry(e, $"{e.Uid}#{original.ToUnixTimeSeconds()}", defaultZone, [], recurrenceRule: null));
        }

        foreach (var e in all.Where(e => e.RecurrenceIdentifier is null))
        {
            if (!e.DtStart!.HasTime) { allDay++; continue; }
            if (IsCancelled(e)) { cancelled++; continue; }

            var excluded = ExceptionStarts(e, defaultZone);
            if (exclusions.TryGetValue(e.Uid!, out var moved)) excluded.AddRange(moved);
            entries.Add(ToEntry(e, e.Uid!, defaultZone, excluded.Distinct().Order().ToList(), RuleOf(e)));
        }

        return new ParsedCalendar(entries, allDay, cancelled);
    }

    private static CalendarEntry ToEntry(
        CalendarEvent e, string externalId, DateTimeZone defaultZone, IReadOnlyList<Instant> excluded, string? recurrenceRule)
    {
        var start = Resolve(e.DtStart!, defaultZone, out var zone);
        var end = e.DtEnd is { HasTime: true } dtEnd
            ? Resolve(dtEnd, defaultZone, out _)
            : e.Duration is { } d && d.ToTimeSpan(e.DtStart!) is var span && span > TimeSpan.Zero ? start + Duration.FromTimeSpan(span) : start + DefaultLength;
        if (end <= start) end = start + DefaultLength;

        var title = string.IsNullOrWhiteSpace(e.Summary) ? "(no title)" : e.Summary.Trim();
        var location = string.IsNullOrWhiteSpace(e.Location) ? null : e.Location.Trim();
        return new CalendarEntry(externalId, title, start, end, zone.Id, location, recurrenceRule, excluded);
    }

    private static string? RuleOf(CalendarEvent e)
    {
        var text = e.RecurrenceRule?.ToString();
        if (string.IsNullOrWhiteSpace(text)) return null;
        text = text.StartsWith("RRULE:", StringComparison.OrdinalIgnoreCase) ? text[6..] : text;
        return OccurrenceExpander.Validate(text) is null ? text : null;   // an unsupported rule becomes a single event
    }

    private static List<Instant> ExceptionStarts(CalendarEvent e, DateTimeZone defaultZone)
    {
        var result = new List<Instant>();
        var first = Resolve(e.DtStart!, defaultZone, out var zone);
        var timeOfDay = first.InZone(zone).TimeOfDay;

        foreach (var start in e.ExceptionDates.GetAllDates())
            {
                result.Add(start.HasTime
                    ? Resolve(start, defaultZone, out _)
                    : zone.ResolveLocal(new LocalDate(start.Year, start.Month, start.Day).At(timeOfDay), Resolvers.LenientResolver).ToInstant());
            }
        return result;
    }

    private static bool IsCancelled(CalendarEvent e) =>
        string.Equals(e.Status, "CANCELLED", StringComparison.OrdinalIgnoreCase);

    /// <summary>The instant a calendar date-time stands for, and the zone to present it in.</summary>
    private static Instant Resolve(CalDateTime value, DateTimeZone defaultZone, out DateTimeZone zone)
    {
        var local = new LocalDateTime(value.Year, value.Month, value.Day, value.Hour, value.Minute, value.Second);

        if (value.IsUtc)
        {
            zone = defaultZone;
            return local.InUtc().ToInstant();
        }

        zone = ZoneFor(value.TzId) ?? defaultZone;
        return zone.ResolveLocal(local, Resolvers.LenientResolver).ToInstant();
    }

    private static DateTimeZone? ZoneFor(string? tzId)
    {
        if (string.IsNullOrWhiteSpace(tzId)) return null;
        if (DateTimeZoneProviders.Tzdb.GetZoneOrNull(tzId) is { } iana) return iana;
        return TimeZoneInfo.TryConvertWindowsIdToIanaId(tzId, out var mapped) ? DateTimeZoneProviders.Tzdb.GetZoneOrNull(mapped) : null;
    }
}
