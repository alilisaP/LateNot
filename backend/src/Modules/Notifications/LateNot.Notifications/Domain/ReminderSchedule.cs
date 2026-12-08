using NodaTime;

namespace LateNot.Notifications.Domain;

/// <summary>One reminder and the instant it becomes due.</summary>
public sealed record Reminder(ReminderStage Stage, Instant DueAt);

/// <param name="EveningTime">Local time of the evening-before reminder.</param>
/// <param name="LeavingSoonLead">How long before the leave time the heads-up is sent.</param>
/// <param name="GetReadyLead">How long before the event starts the "start getting ready" nudge is sent.</param>
/// <param name="Grace">A reminder older than this is considered missed and is not sent late.</param>
public sealed record ReminderRules(LocalTime EveningTime, Duration LeavingSoonLead, Duration GetReadyLead, Duration Grace)
{
    public static readonly ReminderRules Default = new(
        new LocalTime(20, 0), Duration.FromMinutes(20), Duration.FromMinutes(90), Duration.FromMinutes(10));
}

public static class ReminderSchedule
{
    /// <summary>
    /// All reminders for an occurrence that must leave at <paramref name="leaveAt"/> for an event starting at
    /// <paramref name="eventStart"/>, in chronological order.
    /// The evening-before reminder is anchored to the previous calendar day in <paramref name="zone"/>,
    /// so it stays at the same wall-clock time across daylight-saving changes. The "get ready" nudge is left out
    /// when it would not come before the "leaving soon" heads-up (a very long trip), since it would arrive too late to help,
    /// and when <paramref name="includeGetReady"/> is false (leaving straight from a previous event: there is nothing to get ready for).
    /// </summary>
    public static IReadOnlyList<Reminder> Build(
        Instant leaveAt, Instant eventStart, DateTimeZone zone, ReminderRules rules, bool includeGetReady = true)
    {
        var leaveDate = leaveAt.InZone(zone).Date;
        var evening = leaveDate.PlusDays(-1).At(rules.EveningTime).InZoneLeniently(zone).ToInstant();
        var leavingSoon = leaveAt - rules.LeavingSoonLead;

        var reminders = new List<Reminder>
        {
            new(ReminderStage.EveningBefore, evening),
            new(ReminderStage.LeavingSoon, leavingSoon),
            new(ReminderStage.LeaveNow, leaveAt),
        };

        var getReady = eventStart - rules.GetReadyLead;
        if (includeGetReady && getReady < leavingSoon) reminders.Add(new Reminder(ReminderStage.GetReady, getReady));

        return reminders.OrderBy(r => r.DueAt).ToList();
    }

    /// <summary>
    /// The reminders to send right now: due, not yet sent, and not stale. A reminder missed by more than
    /// <see cref="ReminderRules.Grace"/> (app was off, plan created late) is dropped. When several are due at
    /// once, only the latest is returned: "leave now" makes "leaving soon" redundant. Once a reminder was sent,
    /// nothing due earlier than it is sent afterwards.
    /// </summary>
    public static IReadOnlyList<Reminder> Pending(
        IEnumerable<Reminder> reminders, IReadOnlySet<ReminderStage> alreadySent, Instant now, ReminderRules rules)
    {
        var all = reminders.ToList();
        var lastSentDue = all.Where(r => alreadySent.Contains(r.Stage)).Select(r => r.DueAt).DefaultIfEmpty(Instant.MinValue).Max();

        var latest = all
            .Where(r => !alreadySent.Contains(r.Stage) && r.DueAt > lastSentDue && r.DueAt <= now && now - r.DueAt <= rules.Grace)
            .OrderBy(r => r.DueAt)
            .LastOrDefault();

        return latest is null ? [] : [latest];
    }
}
