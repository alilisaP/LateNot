using LateNot.SharedKernel;
using NodaTime;

namespace LateNot.Schedule.Domain;

/// <summary>A linked iCalendar subscription. The address is a secret: never returned or logged.</summary>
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

    public string TimeZoneId { get; private set; } = null!;

    public Instant? LastSyncedAt { get; private set; }
    public string? LastError { get; private set; }

    /// <summary>Locations that could not be placed in the last run; their events are not imported.</summary>
    public List<string> UnresolvedLocations { get; private set; } = [];

    /// <summary>Locations not looked up yet (a run does a limited number).</summary>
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
