using LateNot.Notifications.Domain;
using LateNot.Planning.Contracts;
using LateNot.Schedule.Contracts;
using Microsoft.Extensions.Logging;
using NodaTime;

namespace LateNot.Notifications.Features.Reminders;

/// <summary>
/// One tick of the reminder logic: for upcoming events, send the staged reminders that are due, and, shortly before leaving,
/// compare the live plan with the one the user was last told and send a "changed plan" message when it matters.
/// </summary>
internal sealed class ReminderService(
    IScheduleReader schedule,
    ILeavePlanProvider leavePlans,
    INotificationChannel channel,
    IReminderLog log,
    IPlanNoticeStore notices,
    AlertNotifier alertNotifier,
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
            var status = await GetStatusAsync(evt, now, ct);
            IReadOnlySet<ReminderStage>? alreadySent = null;

            if (status.OnTime is { } info)
            {
                var zone = DateTimeZoneProviders.Tzdb.GetZoneOrNull(info.TimeZoneId) ?? DateTimeZone.Utc;
                var reminders = ReminderSchedule.Build(info.LeaveAt, info.EventStart, zone, rules, includeGetReady: info.Chain is null);

                // Cheap pre-check so most ticks never touch the database.
                if (reminders.Any(r => r.DueAt <= now && now - r.DueAt <= rules.Grace))
                {
                    alreadySent = await log.SentStagesAsync(evt.Id, evt.StartUtc, ct);
                    foreach (var reminder in ReminderSchedule.Pending(reminders, alreadySent, now, rules))
                    {
                        var text = ReminderMessages.Format(reminder.Stage, info, now);
                        if (!await TrySendAsync(text, $"{reminder.Stage} reminder", evt, ct)) continue;

                        await log.RecordAsync(new NotificationLogEntry(evt.Id, evt.StartUtc, reminder.Stage, reminder.DueAt, now, channel.Name, text), ct);
                        await RememberAsync(evt, PlanSnapshot.From(status)!, now, ct);
                        sentCount++;
                    }
                }
            }

            sentCount += await WatchAsync(evt, status, alreadySent, now, ct);

            // Service alerts about the lines this journey uses (detours, stop closures); each is announced once.
            if ((status.OnTime ?? status.Late) is { } plan && await alertNotifier.NotifyAsync(evt, plan, now, ct)) sentCount++;
        }

        return sentCount;
    }

    /// <summary>
    /// Re-planning: tell the user when the plan they were last told is no longer the plan. The baseline is whatever the last
    /// staged reminder or change message said; the first sighting inside the window sets it silently, as there is nothing to correct yet.
    /// </summary>
    private async Task<int> WatchAsync(
        EventForPlanning evt, PlanStatus status, IReadOnlySet<ReminderStage>? alreadySent, Instant now, CancellationToken ct)
    {
        var rules = ChangeRules.Default;
        if (PlanSnapshot.From(status) is not { } current) return 0;
        if (current.LeaveAt - now > rules.Window || now >= evt.StartUtc) return 0;

        var notice = await notices.GetAsync(evt.Id, evt.StartUtc, ct);
        // Nothing was ever said about this occurrence. Unless it is already hopeless (then the user must hear it), just note the plan.
        var previous = notice?.Snapshot ?? (current.Late ? current with { Late = false, Signature = "" } : null);
        if (previous is null)
        {
            notices.Add(new PlanNotice(evt.Id, evt.StartUtc, current, now));
            await notices.SaveAsync(ct);
            return 0;
        }

        if (PlanChangeDetector.Detect(previous, current, notice?.History ?? ChangeHistory.None, now, rules) is not { } change) return 0;

        // Once "leave now" went out the user is on the way; a new route can no longer be acted on, so stay quiet.
        alreadySent ??= await log.SentStagesAsync(evt.Id, evt.StartUtc, ct);
        if (alreadySent.Contains(ReminderStage.LeaveNow)) return 0;

        var text = ReminderMessages.FormatChange(change, (status.OnTime ?? status.Late)!, now);
        if (!await TrySendAsync(text, $"{change.Kind} message", evt, ct)) return 0;

        if (notice is null)
        {
            notice = new PlanNotice(evt.Id, evt.StartUtc, current, now);
            notices.Add(notice);
        }
        notice.Changed(current, now);
        await notices.SaveAsync(ct);
        logger.LogInformation("Told the user about a plan change ({Kind}) for event {EventId}", change.Kind, evt.Id);
        return 1;
    }

    /// <summary>Records what the user has just been told as the baseline for later comparisons.</summary>
    private async Task RememberAsync(EventForPlanning evt, PlanSnapshot told, Instant now, CancellationToken ct)
    {
        var notice = await notices.GetAsync(evt.Id, evt.StartUtc, ct);
        if (notice is null) notices.Add(new PlanNotice(evt.Id, evt.StartUtc, told, now));
        else notice.Told(told, now);
        await notices.SaveAsync(ct);
    }

    private async Task<bool> TrySendAsync(string text, string what, EventForPlanning evt, CancellationToken ct)
    {
        try
        {
            if (await channel.SendAsync(text, ct)) return true;
            logger.LogInformation("{What} for event {EventId} is due but {Channel} has no destination yet", what, evt.Id, channel.Name);
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(e, "Sending the {What} for event {EventId} failed; will retry while it is still fresh", what, evt.Id);
        }
        return false;
    }

    private async Task<PlanStatus> GetStatusAsync(EventForPlanning evt, Instant now, CancellationToken ct)
    {
        if (cache.TryGet(evt.Id, evt.StartUtc, now, out var cached)) return cached;
        try
        {
            var status = await leavePlans.GetPlanStatusAsync(evt.Id, evt.StartUtc, ct);
            cache.Set(evt.Id, evt.StartUtc, status, now);
            return status;
        }
        catch (LeavePlanUnavailableException e)
        {
            logger.LogWarning(e, "Journey planner unavailable; skipping event {EventId} this tick", evt.Id);
            return PlanStatus.Nothing;
        }
    }
}
