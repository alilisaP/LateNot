using LateNot.SharedKernel;
using NodaTime;

namespace LateNot.Notifications.Domain;

/// <summary>A service alert the user was told about; announced once, again only when its text changes.</summary>
public class AlertNotice : IOwnedByUser
{
    private AlertNotice() { }

    public AlertNotice(string alertId, string fingerprint, Instant notifiedAt, Guid eventId, Instant occurrenceStart)
    {
        Id = Guid.NewGuid();
        AlertId = alertId;
        Fingerprint = fingerprint;
        NotifiedAt = notifiedAt;
        EventId = eventId;
        OccurrenceStart = occurrenceStart;
    }

    public Guid Id { get; private set; }
    public Guid OwnerId { get; private set; }
    public string AlertId { get; private set; } = null!;

    public string Fingerprint { get; private set; } = null!;

    public Instant NotifiedAt { get; private set; }

    /// <summary>The occurrence whose plan made the alert relevant (tracing only).</summary>
    public Guid EventId { get; private set; }
    public Instant OccurrenceStart { get; private set; }

    public void Renotified(string fingerprint, Instant notifiedAt, Guid eventId, Instant occurrenceStart)
    {
        Fingerprint = fingerprint;
        NotifiedAt = notifiedAt;
        EventId = eventId;
        OccurrenceStart = occurrenceStart;
    }
}
