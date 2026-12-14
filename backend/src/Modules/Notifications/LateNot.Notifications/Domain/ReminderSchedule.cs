using NodaTime;

namespace LateNot.Notifications.Domain;

public sealed record Reminder(ReminderStage Stage, Instant DueAt);

/// <param name="EveningTime">Local time of the evening-before reminder.</param>
/// <param name="Grace">A reminder older than this counts as missed and is not sent.</param>
public sealed record ReminderRules(LocalTime EveningTime, Duration LeavingSoonLead, Duration GetReadyLead, Duration Grace)
{
    public static readonly ReminderRules Default = new(
        new LocalTime(20, 0), Duration.FromMinutes(20), Duration.FromMinutes(90), Duration.FromMinutes(10));
}

public static class ReminderSchedule
{
    /// <summary>
    /// All reminders for an occurrence, in order. The evening-before one is anchored to the previous local day (DST-safe);
    /// "get ready" is left out when it would not precede the heads-up or when includeGetReady is false.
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
    /// The reminders to send now: due, unsent, not stale. Only the latest of several due ones is returned,
    /// and nothing older than an already sent reminder.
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
