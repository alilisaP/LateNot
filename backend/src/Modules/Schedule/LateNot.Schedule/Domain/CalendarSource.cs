using LateNot.SharedKernel;
using NodaTime;

namespace LateNot.Schedule.Domain;

/// <summary>
/// A calendar the user linked by its iCalendar (.ics) subscription address. The address is a secret (anyone holding a
/// Google "secret address" can read the calendar), so it is never returned by the API or written to logs.
/// </summary>
public class CalendarSource : IOwnedByUser
{
    private CalendarSource() { }

    public CalendarSource(string name, Uri url, string timeZoneId)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("Calendar name is required.", nameof(name));
        if (DateTimeZoneProviders.Tzdb.GetZoneOrNull(timeZoneId) is null)
            throw new ArgumentException($"Unknown time zone '{timeZoneId}'.", nameof(timeZoneId));

        Id = Guid.NewGuid();
        Name = name.Trim();
        Url = url.AbsoluteUri;
        TimeZoneId = timeZoneId;
    }

    public Guid Id { get; private set; }
    public Guid OwnerId { get; private set; }
    public string Name { get; private set; } = null!;
    public string Url { get; private set; } = null!;

    /// <summary>Zone in which events given in UTC or without a zone are shown.</summary>
    public string TimeZoneId { get; private set; } = null!;

    public Instant? LastSyncedAt { get; private set; }
    public string? LastError { get; private set; }

    /// <summary>Locations that could not be turned into coordinates in the last run; their events are not imported until they can.</summary>
    public List<string> UnresolvedLocations { get; private set; } = [];

    /// <summary>Locations still waiting to be looked up (a run only does a limited number of lookups).</summary>
    public int PendingLocations { get; private set; }

    public void RecordSuccess(Instant now, IEnumerable<string> unresolved, int pending)
    {
        LastSyncedAt = now;
        LastError = null;
        UnresolvedLocations = unresolved.ToList();
        PendingLocations = pending;
    }

    public void RecordFailure(Instant now, string message)
    {
        LastSyncedAt = now;
        LastError = message.Length > 500 ? message[..500] : message;
    }
}
