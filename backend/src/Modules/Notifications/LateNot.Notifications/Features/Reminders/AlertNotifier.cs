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

/// <param name="Lookahead">Alerts are raised only when leaving is at most this far away.</param>
/// <param name="MaxListed">More notices than this are summed up as "+N more".</param>
internal sealed record AlertRules(Duration Lookahead, int MaxListed)
{
    public static readonly AlertRules Default = new(Duration.FromHours(12), 3);
}

internal interface IAlertNoticeStore
{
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
            // Another tick announced it first: drop our copies, the stored ones win.
            foreach (var entry in db.ChangeTracker.Entries<AlertNotice>().Where(e => e.State == EntityState.Added).ToList())
                entry.State = EntityState.Detached;
        }
    }
}

/// <summary>Announces service alerts on the journey's lines once each (again if edited), bundled in one message.</summary>
internal sealed class AlertNotifier(
    ILiveAlerts alerts, IAlertNoticeStore store, INotificationChannel channel, ILogger<AlertNotifier> logger)
{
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

        // Notices summed up as "+N more" count as told too.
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

    /// <summary>Changes with the title or text, so an edited alert is announced again.</summary>
    internal static string FingerprintOf(LineAlert alert) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{alert.Header}\n{alert.Description}")))[..16];
}
