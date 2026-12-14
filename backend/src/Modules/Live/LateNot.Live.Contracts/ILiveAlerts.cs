using NodaTime;

namespace LateNot.Live.Contracts;

/// <summary>What the alerts feed says about the lines a journey uses.</summary>
public interface ILiveAlerts
{
    /// <summary>Alerts mentioning any of the lines (e.g. "17", "L21") that apply between from and to; in memory.</summary>
    IReadOnlyList<LineAlert> GetAlertsForLines(IReadOnlyCollection<string> lines, Instant from, Instant to);
}

/// <param name="Id">Stable across edits of the notice.</param>
/// <param name="Header">One-line title, in Polish as published.</param>
/// <param name="Description">The full text; may be null.</param>
public sealed record LineAlert(string Id, string Header, string? Description, IReadOnlyList<string> Lines, string Effect);
