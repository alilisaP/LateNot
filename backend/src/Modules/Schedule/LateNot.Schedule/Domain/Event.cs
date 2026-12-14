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

    public string TimeZoneId { get; private set; } = null!;

    public int ArriveEarlyMinutes { get; private set; }
    public string? Notes { get; private set; }

    /// <summary>iCalendar RRULE evaluated on the local wall clock; null for a one-off.</summary>
    public string? RecurrenceRule { get; private set; }

    public bool IsRecurring => RecurrenceRule is not null;

    /// <summary>Occurrences that do not happen (cancelled or moved), by start.</summary>
    public List<Instant> ExcludedStarts { get; private set; } = [];

    /// <summary>The calendar feed this event came from; null when entered by hand.</summary>
    public Guid? SourceId { get; private set; }

    /// <summary>The event's UID in that feed.</summary>
    public string? ExternalId { get; private set; }

    public bool IsImported => SourceId is not null;

    /// <summary>Stops syncing: the event becomes an ordinary one.</summary>
    public void DetachFromSource()
    {
        SourceId = null;
        ExternalId = null;
    }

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

    /// <summary>Brings an imported event in line with its feed entry; returns whether anything changed.</summary>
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

    /// <summary>
    /// Changes a one-off or the whole series. Skipped dates follow a change of time of day, and are forgotten when the rule,
    /// zone or first date change.
    /// </summary>
    public void Update(string title, Guid placeId, Instant startUtc, Instant endUtc, string timeZoneId,
        int arriveEarlyMinutes, string? notes, string? recurrenceRule)
    {
        if (IsImported)
            throw new InvalidOperationException("An imported event is changed in its calendar; the next sync would undo the change.");

        var oldStart = StartUtc;
        var oldZone = DateTimeZoneProviders.Tzdb[TimeZoneId];
        var sameShape = TimeZoneId == timeZoneId && RecurrenceRule == NormalizeRule(recurrenceRule);

        Retitle(title);
        PlaceId = placeId;
        Reschedule(startUtc, endUtc, timeZoneId);
        SetArriveEarly(arriveEarlyMinutes);
        Notes = notes;
        Recur(recurrenceRule);

        var zone = DateTimeZoneProviders.Tzdb[timeZoneId];
        var sameFirstDate = oldStart.InZone(oldZone).Date == startUtc.InZone(zone).Date;
        if (!sameShape || !sameFirstDate)
        {
            ExcludedStarts = [];
            return;
        }

        // Only the time of day moved: carry skipped dates along.
        var newTime = startUtc.InZone(zone).TimeOfDay;
        ExcludedStarts = ExcludedStarts
            .Select(x => x.InZone(zone).Date.At(newTime).InZoneLeniently(zone).ToInstant())
            .ToList();
    }

    /// <summary>Skips one occurrence; start must be exactly an occurrence's start.</summary>
    /// <exception cref="InvalidOperationException">The event does not repeat.</exception>
    /// <exception cref="ArgumentException">Not an occurrence of this series.</exception>
    public void ExcludeOccurrence(Instant start)
    {
        if (!IsRecurring)
            throw new InvalidOperationException("A one-off event has no occurrences to skip; delete the event.");
        if (ExcludedStarts.Contains(start)) return;
        if (!OccurrencesBetween(start, start + Duration.Epsilon).Any(o => o.Start == start))
            throw new ArgumentException("That is not an occurrence of this event.", nameof(start));
        ExcludedStarts.Add(start);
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

    public IReadOnlyList<Occurrence> OccurrencesBetween(Instant from, Instant to) =>
        OccurrenceExpander.Expand(StartUtc, EndUtc, TimeZoneId, RecurrenceRule, from, to, ExcludedStarts);

    public void SetArriveEarly(int minutes)
    {
        if (minutes is < 0 or > 240)
            throw new ArgumentOutOfRangeException(nameof(minutes), "Arrive-early must be between 0 and 240 minutes.");
        ArriveEarlyMinutes = minutes;
    }
}
