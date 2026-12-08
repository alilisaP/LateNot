using LateNot.Planning.Contracts;
using NodaTime;

namespace LateNot.Notifications.Domain;

/// <summary>What the user was last told (or would be told) about an occurrence: when to leave and what to take.</summary>
/// <param name="Signature">The rides in order (see <see cref="PlanSnapshot.SignatureOf"/>); two plans with the same signature take the same vehicles.</param>
/// <param name="Late">Delays made every journey late, and this is the soonest one.</param>
public sealed record PlanSnapshot(Instant LeaveAt, string Signature, bool Late)
{
    /// <summary>Null when there is no plan to compare (no origin, unknown event, or nothing can still be started).</summary>
    public static PlanSnapshot? From(PlanStatus status) => status switch
    {
        { OnTime: { } info } => new PlanSnapshot(info.LeaveAt, SignatureOf(info), Late: false),
        { Late: { } info } => new PlanSnapshot(info.LeaveAt, SignatureOf(info), Late: true),
        _ => null,
    };

    /// <summary>Mode, line and boarding stop of every ride: "Tram:17@Stawki|Bus:160@Rondo". Walks and times are left out on purpose.</summary>
    public static string SignatureOf(LeaveInfo info) =>
        string.Join('|', info.Steps.Where(s => !s.IsWalk).Select(s => $"{s.Mode}:{s.Line}@{s.From}"));
}

public enum PlanChangeKind
{
    /// <summary>Same vehicles, but you have to leave at a different time (a delay, or a vehicle that caught up).</summary>
    LeaveTimeMoved,

    /// <summary>A different journey is now the recommended one.</summary>
    RouteChanged,

    /// <summary>Delays made every journey arrive after the deadline.</summary>
    CannotMakeIt,

    /// <summary>A journey that arrives in time exists again after <see cref="CannotMakeIt"/>.</summary>
    BackOnTrack,
}

public sealed record PlanChange(PlanChangeKind Kind, PlanSnapshot Previous, PlanSnapshot Current);

/// <param name="MinLeaveShift">Smaller moves of the leave time are not worth a message (the brief: only changes of 2 minutes or more).</param>
/// <param name="MinGap">At least this long between two change messages for the same occurrence.</param>
/// <param name="MaxNotices">No more than this many change messages per occurrence, however much the plan wobbles.</param>
/// <param name="Window">Changes are only reported when the leave time is at most this far away; earlier, the staged reminders carry the then-current plan anyway.</param>
public sealed record ChangeRules(Duration MinLeaveShift, Duration MinGap, int MaxNotices, Duration Window)
{
    public static readonly ChangeRules Default = new(Duration.FromMinutes(2), Duration.FromMinutes(3), 4, Duration.FromMinutes(60));
}

/// <param name="Notices">How many change messages were already sent for this occurrence.</param>
public readonly record struct ChangeHistory(int Notices, Instant? LastNoticeAt)
{
    public static readonly ChangeHistory None = new(0, null);
}

/// <summary>Decides whether the plan has changed enough, and in the right moment, to tell the user.</summary>
public static class PlanChangeDetector
{
    public static PlanChange? Detect(PlanSnapshot previous, PlanSnapshot current, ChangeHistory history, Instant now, ChangeRules rules)
    {
        if (current.LeaveAt - now > rules.Window) return null;
        if (history.Notices >= rules.MaxNotices) return null;
        if (history.LastNoticeAt is { } last && now - last < rules.MinGap) return null;

        PlanChangeKind? kind =
            current.Late ? (previous.Late ? null : PlanChangeKind.CannotMakeIt)
            : previous.Late ? PlanChangeKind.BackOnTrack
            : previous.Signature != current.Signature ? PlanChangeKind.RouteChanged
            : Math.Abs((current.LeaveAt - previous.LeaveAt).TotalSeconds) >= rules.MinLeaveShift.TotalSeconds ? PlanChangeKind.LeaveTimeMoved
            : null;

        return kind is { } k ? new PlanChange(k, previous, current) : null;
    }
}
