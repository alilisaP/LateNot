using LateNot.Planning.Contracts;
using NodaTime;

namespace LateNot.Notifications.Domain;

/// <summary>What the user was last told about an occurrence.</summary>
/// <param name="Signature">The rides in order; equal signatures mean the same vehicles.</param>
public sealed record PlanSnapshot(Instant LeaveAt, string Signature, bool Late)
{
    public static PlanSnapshot? From(PlanStatus status) => status switch
    {
        { OnTime: { } info } => new PlanSnapshot(info.LeaveAt, SignatureOf(info), Late: false),
        { Late: { } info } => new PlanSnapshot(info.LeaveAt, SignatureOf(info), Late: true),
        _ => null,
    };

    /// <summary>Mode, line and boarding stop of every ride, e.g. "Tram:17@Stawki|Bus:160@Rondo".</summary>
    public static string SignatureOf(LeaveInfo info) =>
        string.Join('|', info.Steps.Where(s => !s.IsWalk).Select(s => $"{s.Mode}:{s.Line}@{s.From}"));
}

public enum PlanChangeKind
{
    /// <summary>Same vehicles, different leave time.</summary>
    LeaveTimeMoved,

    /// <summary>A different journey is now recommended.</summary>
    RouteChanged,

    /// <summary>Delays made every journey arrive late.</summary>
    CannotMakeIt,

    /// <summary>A journey arrives in time again after <see cref="CannotMakeIt"/>.</summary>
    BackOnTrack,
}

public sealed record PlanChange(PlanChangeKind Kind, PlanSnapshot Previous, PlanSnapshot Current);

/// <param name="MinLeaveShift">Smaller shifts of the leave time are not worth a message.</param>
/// <param name="MinGap">Minimum time between two messages for one occurrence.</param>
/// <param name="MaxNotices">Maximum messages per occurrence.</param>
/// <param name="Window">Changes are reported only within this time of the leave time.</param>
public sealed record ChangeRules(Duration MinLeaveShift, Duration MinGap, int MaxNotices, Duration Window)
{
    public static readonly ChangeRules Default = new(Duration.FromMinutes(2), Duration.FromMinutes(3), 4, Duration.FromMinutes(60));
}

public readonly record struct ChangeHistory(int Notices, Instant? LastNoticeAt)
{
    public static readonly ChangeHistory None = new(0, null);
}

/// <summary>Decides whether the plan changed enough, at the right moment, to tell the user.</summary>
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
