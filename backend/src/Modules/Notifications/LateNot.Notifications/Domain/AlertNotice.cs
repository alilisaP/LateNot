using LateNot.SharedKernel;
using NodaTime;

namespace LateNot.Notifications.Domain;

/// <summary>
/// A service alert the user was told about. Alerts stay in the feed for days or weeks, so each one is announced once
/// (per user), and again only when its text changes (<see cref="Fingerprint"/>).
/// </summary>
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

    /// <summary>A short hash of the alert's text when it was announced.</summary>
    public string Fingerprint { get; private set; } = null!;

    public Instant NotifiedAt { get; private set; }

    /// <summary>The occurrence whose plan made the alert relevant (for tracing; it does not scope the notice).</summary>
    public Guid EventId { get; private set; }
    public Instant OccurrenceStart { get; private set; }

    /// <summary>The alert was edited and announced again.</summary>
    public void Renotified(string fingerprint, Instant notifiedAt, Guid eventId, Instant occurrenceStart)
    {
        Fingerprint = fingerprint;
        NotifiedAt = notifiedAt;
        EventId = eventId;
        OccurrenceStart = occurrenceStart;
    }
}
