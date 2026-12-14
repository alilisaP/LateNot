using LateNot.Notifications.Domain;
using LateNot.Notifications.Infrastructure;
using Microsoft.EntityFrameworkCore;
using NodaTime;

namespace LateNot.Notifications.Features.Reminders;

/// <summary>Reminders already sent; keeps sending idempotent across ticks and restarts.</summary>
internal interface IReminderLog
{
    Task<IReadOnlySet<ReminderStage>> SentStagesAsync(Guid eventId, Instant occurrenceStart, CancellationToken ct = default);

    Task RecordAsync(NotificationLogEntry entry, CancellationToken ct = default);
}

internal sealed class EfReminderLog(NotificationsDbContext db) : IReminderLog
{
    public async Task<IReadOnlySet<ReminderStage>> SentStagesAsync(Guid eventId, Instant occurrenceStart, CancellationToken ct = default)
        => (await db.NotificationLog.AsNoTracking()
            .Where(e => e.EventId == eventId
                && (e.OccurrenceStart == occurrenceStart || e.OccurrenceStart == NotificationLogEntry.LegacyOccurrence))
            .Select(e => e.Stage).ToListAsync(ct)).ToHashSet();

    public async Task RecordAsync(NotificationLogEntry entry, CancellationToken ct = default)
    {
        db.NotificationLog.Add(entry);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Another tick recorded it first.
            db.Entry(entry).State = EntityState.Detached;
        }
    }
}
