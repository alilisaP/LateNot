using LateNot.SharedKernel;
using NodaTime;

namespace LateNot.Schedule.Domain;

public class Event : IOwnedByUser
{
    private Event() { }

    public Event(string title, Guid placeId, Instant startUtc, Instant endUtc, string timeZoneId,
        int arriveEarlyMinutes = 0, string? notes = null)
    {
        Id = Guid.NewGuid();
        PlaceId = placeId;
        Reschedule(startUtc, endUtc, timeZoneId);
        Retitle(title);
        SetArriveEarly(arriveEarlyMinutes);
        Notes = notes;
    }

    public Guid Id { get; private set; }
    public Guid OwnerId { get; private set; }
    public string Title { get; private set; } = null!;
    public Guid PlaceId { get; private set; }
    public Place Place { get; private set; } = null!;
    public Instant StartUtc { get; private set; }
    public Instant EndUtc { get; private set; }

    /// <summary>IANA zone the event was entered in (e.g. Europe/Warsaw); needed for DST-correct recurrence later.</summary>
    public string TimeZoneId { get; private set; } = null!;

    public int ArriveEarlyMinutes { get; private set; }
    public string? Notes { get; private set; }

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

    public void SetArriveEarly(int minutes)
    {
        if (minutes is < 0 or > 240)
            throw new ArgumentOutOfRangeException(nameof(minutes), "Arrive-early must be between 0 and 240 minutes.");
        ArriveEarlyMinutes = minutes;
    }
}
