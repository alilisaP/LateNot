using LateNot.SharedKernel;
using NodaTime;

namespace LateNot.Notifications.Domain;

/// <summary>
/// A reminder that was sent. An occurrence is identified by its event and its start time; the unique
/// (EventId, OccurrenceStart, Stage) index makes sending idempotent: after a restart or a double tick, the same
/// stage is never sent twice for an occurrence, while each date of a recurring event gets its own reminders.
/// </summary>
public class NotificationLogEntry : IOwnedByUser
{
    /// <summary>
    /// <see cref="OccurrenceStart"/> of rows written before recurring events existed. Those events were one-offs,
    /// so such a row counts for the event's only occurrence whatever its start is.
    /// </summary>
    public static readonly Instant LegacyOccurrence = Instant.FromUnixTimeSeconds(0);

    private NotificationLogEntry() { }

    public NotificationLogEntry(Guid eventId, Instant occurrenceStart, ReminderStage stage, Instant dueAt, Instant sentAt, string channel, string message)
    {
        Id = Guid.NewGuid();
        EventId = eventId;
        OccurrenceStart = occurrenceStart;
        Stage = stage;
        DueAt = dueAt;
        SentAt = sentAt;
        Channel = channel;
        Message = message;
    }

    public Guid Id { get; private set; }
    public Guid OwnerId { get; private set; }
    public Guid EventId { get; private set; }
    public Instant OccurrenceStart { get; private set; }
    public ReminderStage Stage { get; private set; }
    public Instant DueAt { get; private set; }
    public Instant SentAt { get; private set; }
    public string Channel { get; private set; } = null!;
    public string Message { get; private set; } = null!;
}
