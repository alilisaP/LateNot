using System.Security.Cryptography;
using System.Text;
using LateNot.Live.Contracts;
using LateNot.Notifications.Domain;
using LateNot.Notifications.Infrastructure;
using LateNot.Planning.Contracts;
using LateNot.Schedule.Contracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NodaTime;

namespace LateNot.Notifications.Features.Reminders;

/// <param name="Lookahead">Alerts are only raised when leaving is at most this far away; before that the plan may still change.</param>
/// <param name="MaxListed">More notices than this are summed up as "+N more" so one message never becomes a wall of text.</param>
internal sealed record AlertRules(Duration Lookahead, int MaxListed)
{
    public static readonly AlertRules Default = new(Duration.FromHours(12), 3);
}

/// <summary>Where the alerts the user was already told about are kept.</summary>
internal interface IAlertNoticeStore
{
    /// <summary>The stored notices for these alert ids, tracked so changes are saved by <see cref="SaveAsync"/>.</summary>
    Task<IReadOnlyList<AlertNotice>> GetAsync(IReadOnlyCollection<string> alertIds, CancellationToken ct = default);

    void Add(AlertNotice notice);

    Task SaveAsync(CancellationToken ct = default);
}

internal sealed class EfAlertNoticeStore(NotificationsDbContext db) : IAlertNoticeStore
{
    public async Task<IReadOnlyList<AlertNotice>> GetAsync(IReadOnlyCollection<string> alertIds, CancellationToken ct = default) =>
        await db.AlertNotices.Where(n => alertIds.Contains(n.AlertId)).ToListAsync(ct);

    public void Add(AlertNotice notice) => db.AlertNotices.Add(notice);

    public async Task SaveAsync(CancellationToken ct = default)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // The unique (owner, alert) index fired: an earlier tick announced it already. Forget our copies; the stored ones win.
            foreach (var entry in db.ChangeTracker.Entries<AlertNotice>().Where(e => e.State == EntityState.Added).ToList())
                entry.State = EntityState.Detached;
        }
    }
}

/// <summary>
/// Tells the user about service alerts (detours, stop closures, changed timetables) on the lines of their planned journey.
/// Each alert is announced once, and again only if its text changes. One message bundles everything new for a journey.
/// </summary>
internal sealed class AlertNotifier(
    ILiveAlerts alerts, IAlertNoticeStore store, INotificationChannel channel, ILogger<AlertNotifier> logger)
{
    /// <returns>Whether a message was sent.</returns>
    public async Task<bool> NotifyAsync(EventForPlanning evt, LeaveInfo plan, Instant now, CancellationToken ct = default)
    {
        var rules = AlertRules.Default;
        if (plan.LeaveAt - now > rules.Lookahead || now >= plan.EventStart) return false;

        var lines = plan.Steps.Where(s => !s.IsWalk && s.Line is not null).Select(s => s.Line!).Distinct().ToList();
        if (lines.Count == 0) return false;

        var hits = alerts.GetAlertsForLines(lines, plan.LeaveAt, plan.ArrivesAt);
        if (hits.Count == 0) return false;

        var known = (await store.GetAsync(hits.Select(h => h.Id).ToList(), ct)).ToDictionary(n => n.AlertId);
        var fresh = hits.Where(h => !known.TryGetValue(h.Id, out var n) || n.Fingerprint != FingerprintOf(h)).ToList();
        if (fresh.Count == 0) return false;

        var text = ReminderMessages.FormatAlerts(fresh, plan, rules.MaxListed);
        try
        {
            if (!await channel.SendAsync(text, ct))
            {
                logger.LogInformation("Service alerts for event {EventId} are ready but {Channel} has no destination yet", evt.Id, channel.Name);
                return false;
            }
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            logger.LogWarning(e, "Sending the service alerts for event {EventId} failed; will retry", evt.Id);
            return false;
        }

        // Everything in the message counts as told, including the ones summed up as "+N more".
        foreach (var alert in fresh)
        {
            var fingerprint = FingerprintOf(alert);
            if (known.TryGetValue(alert.Id, out var existing)) existing.Renotified(fingerprint, now, evt.Id, evt.StartUtc);
            else store.Add(new AlertNotice(alert.Id, fingerprint, now, evt.Id, evt.StartUtc));
        }
        await store.SaveAsync(ct);
        logger.LogInformation("Told the user about {Count} service alert(s) for event {EventId}", fresh.Count, evt.Id);
        return true;
    }

    /// <summary>Changes with the title or the text, so an edited alert is announced again but an unchanged one never is.</summary>
    internal static string FingerprintOf(LineAlert alert) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{alert.Header}\n{alert.Description}")))[..16];
}
