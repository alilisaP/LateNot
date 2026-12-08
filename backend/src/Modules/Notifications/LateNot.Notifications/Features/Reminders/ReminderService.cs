using LateNot.Notifications.Domain;
using LateNot.Planning.Contracts;
using LateNot.Schedule.Contracts;
using Microsoft.Extensions.Logging;
using NodaTime;

namespace LateNot.Notifications.Features.Reminders;

/// <summary>One tick of the reminder logic: find due, unsent reminders for upcoming events and send them.</summary>
internal sealed class ReminderService(
    IScheduleReader schedule,
    ILeavePlanProvider leavePlans,
    INotificationChannel channel,
    IReminderLog log,
    LeaveInfoCache cache,
    IClock clock,
    ILogger<ReminderService> logger)
{
    /// <summary>The evening-before reminder can be more than a day ahead of the event, so look further out than that.</summary>
    public static readonly Duration Horizon = Duration.FromHours(36);

    public async Task<int> RunOnceAsync(CancellationToken ct = default)
    {
        var rules = ReminderRules.Default;
        var now = clock.GetCurrentInstant();
        var sentCount = 0;

        // One entry per occurrence, so each date of a recurring event is handled on its own.
        foreach (var evt in await schedule.GetEventsStartingBetweenAsync(now, now + Horizon, ct))
        {
            var info = await GetLeaveInfoAsync(evt, now, ct);
            if (info is null) continue;

            var zone = DateTimeZoneProviders.Tzdb.GetZoneOrNull(info.TimeZoneId) ?? DateTimeZone.Utc;
            var reminders = ReminderSchedule.Build(info.LeaveAt, info.EventStart, zone, rules, includeGetReady: info.Chain is null);

            // Cheap pre-check so most ticks never touch the database.
            if (!reminders.Any(r => r.DueAt <= now && now - r.DueAt <= rules.Grace)) continue;

            var alreadySent = await log.SentStagesAsync(evt.Id, evt.StartUtc, ct);
            foreach (var reminder in ReminderSchedule.Pending(reminders, alreadySent, now, rules))
            {
                var text = ReminderMessages.Format(reminder.Stage, info, now);
                try
                {
                    if (!await channel.SendAsync(text, ct))
                    {
                        logger.LogInformation("{Stage} reminder for event {EventId} is due but {Channel} has no destination yet",
                            reminder.Stage, evt.Id, channel.Name);
                        continue;
                    }
                }
                catch (Exception e) when (!ct.IsCancellationRequested)
                {
                    logger.LogWarning(e, "Sending the {Stage} reminder for event {EventId} failed; will retry while it is still fresh",
                        reminder.Stage, evt.Id);
                    continue;
                }

                await log.RecordAsync(new NotificationLogEntry(evt.Id, evt.StartUtc, reminder.Stage, reminder.DueAt, now, channel.Name, text), ct);
                sentCount++;
            }
        }

        return sentCount;
    }

    private async Task<LeaveInfo?> GetLeaveInfoAsync(EventForPlanning evt, Instant now, CancellationToken ct)
    {
        if (cache.TryGet(evt.Id, evt.StartUtc, now, out var cached)) return cached;
        try
        {
            var info = await leavePlans.GetLeaveInfoAsync(evt.Id, evt.StartUtc, ct);
            cache.Set(evt.Id, evt.StartUtc, info, now);
            return info;
        }
        catch (LeavePlanUnavailableException e)
        {
            logger.LogWarning(e, "Journey planner unavailable; skipping event {EventId} this tick", evt.Id);
            return null;
        }
    }
}
