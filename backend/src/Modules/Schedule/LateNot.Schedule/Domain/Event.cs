using LateNot.SharedKernel;
using NodaTime;

namespace LateNot.Schedule.Domain;

public class Event : IOwnedByUser
{
    private Event() { }

    public Event(string title, Guid placeId, Instant startUtc, Instant endUtc, string timeZoneId,
        int arriveEarlyMinutes = 0, string? notes = null, string? recurrenceRule = null)
    {
        Id = Guid.NewGuid();
        PlaceId = placeId;
        Reschedule(startUtc, endUtc, timeZoneId);
        Retitle(title);
        SetArriveEarly(arriveEarlyMinutes);
        Notes = notes;
        Recur(recurrenceRule);
    }

    public Guid Id { get; private set; }
    public Guid OwnerId { get; private set; }
    public string Title { get; private set; } = null!;
    public Guid PlaceId { get; private set; }
    public Place Place { get; private set; } = null!;
    public Instant StartUtc { get; private set; }
    public Instant EndUtc { get; private set; }

    //IANA zone the event was entered in
    public string TimeZoneId { get; private set; } = null!;

    public int ArriveEarlyMinutes { get; private set; }
    public string? Notes { get; private set; }

    /// <summary>iCalendar RRULE (e.g. <c>FREQ=WEEKLY;BYDAY=MO,WE</c>) evaluated on the local wall clock; null for a one-off event. The event's own start/end are the first occurrence.</summary>
    public string? RecurrenceRule { get; private set; }

    public bool IsRecurring => RecurrenceRule is not null;

    /// <summary>Occurrences of the series that do not happen (cancelled, or moved and imported as their own event), by start instant.</summary>
    public List<Instant> ExcludedStarts { get; private set; } = [];

    /// <summary>The calendar feed this event was imported from; null for events entered by hand. Syncing overwrites imported events.</summary>
    public Guid? SourceId { get; private set; }

    /// <summary>The event's id inside that feed (its UID, so repeated syncs update instead of duplicating).</summary>
    public string? ExternalId { get; private set; }

    public bool IsImported => SourceId is not null;

    /// <summary>Stops syncing this event: it stays in the schedule as an ordinary event.</summary>
    public void DetachFromSource()
    {
        SourceId = null;
        ExternalId = null;
    }

    /// <summary>A new event created from a feed entry.</summary>
    public static Event Import(Guid sourceId, string externalId, string title, Guid placeId, Instant start, Instant end,
        string timeZoneId, string? recurrenceRule, IReadOnlyList<Instant> excludedStarts)
    {
        var evt = new Event(title, placeId, start, end, timeZoneId, recurrenceRule: recurrenceRule)
        {
            SourceId = sourceId,
            ExternalId = externalId,
        };
        evt.ExcludedStarts = excludedStarts.ToList();
        return evt;
    }

    /// <summary>Brings an imported event in line with its feed entry. Returns whether anything changed.</summary>
    public bool UpdateFromImport(string title, Guid placeId, Instant start, Instant end, string timeZoneId,
        string? recurrenceRule, IReadOnlyList<Instant> excludedStarts)
    {
        var normalizedTitle = title.Trim();
        var normalizedRule = NormalizeRule(recurrenceRule);
        var changed = Title != normalizedTitle || PlaceId != placeId || StartUtc != start || EndUtc != end
            || TimeZoneId != timeZoneId || RecurrenceRule != normalizedRule || !ExcludedStarts.SequenceEqual(excludedStarts);
        if (!changed) return false;

        Retitle(title);
        PlaceId = placeId;
        Reschedule(start, end, timeZoneId);
        Recur(recurrenceRule);
        ExcludedStarts = excludedStarts.ToList();
        return true;
    }

    public void Retitle(string title)
    {
        if (string.IsNullOrWhiteSpace(title))
            throw new ArgumentException("Event title is required.", nameof(title));
        Title = title.Trim();
    }

    public void Reschedule(Instant startUtc, Instant endUtc, string timeZoneId)
    {
        if (endUtc <= startUtc)
            throw new ArgumentException("Event must end after it starts.", nameof(endUtc));
        if (DateTimeZoneProviders.Tzdb.GetZoneOrNull(timeZoneId) is null)
            throw new ArgumentException($"Unknown time zone '{timeZoneId}'.", nameof(timeZoneId));
        StartUtc = startUtc;
        EndUtc = endUtc;
        TimeZoneId = timeZoneId;
    }

    public void Recur(string? recurrenceRule)
    {
        if (string.IsNullOrWhiteSpace(recurrenceRule))
        {
            RecurrenceRule = null;
            return;
        }
        var rule = NormalizeRule(recurrenceRule)!;
        if (OccurrenceExpander.Validate(rule) is { } problem)
            throw new ArgumentException(problem, nameof(recurrenceRule));
        RecurrenceRule = rule;
    }

    private static string? NormalizeRule(string? recurrenceRule)
    {
        if (string.IsNullOrWhiteSpace(recurrenceRule)) return null;
        var rule = recurrenceRule.Trim();
        return rule.StartsWith("RRULE:", StringComparison.OrdinalIgnoreCase) ? rule[6..] : rule;
    }

    /// <summary>Occurrences starting in [from, to); a one-off event has at most one.</summary>
    public IReadOnlyList<Occurrence> OccurrencesBetween(Instant from, Instant to) =>
        OccurrenceExpander.Expand(StartUtc, EndUtc, TimeZoneId, RecurrenceRule, from, to, ExcludedStarts);

    public void SetArriveEarly(int minutes)
    {
        if (minutes is < 0 or > 240)
            throw new ArgumentOutOfRangeException(nameof(minutes), "Arrive-early must be between 0 and 240 minutes.");
        ArriveEarlyMinutes = minutes;
    }
}
