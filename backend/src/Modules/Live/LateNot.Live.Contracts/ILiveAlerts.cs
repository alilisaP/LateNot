using NodaTime;

namespace LateNot.Live.Contracts;

/// <summary>What the service-alerts feed says about the lines a journey uses, as other modules (reminders) need to know it.</summary>
public interface ILiveAlerts
{
    /// <summary>
    /// The alerts that mention any of <paramref name="lines"/> (line numbers such as "17" or "L21") and apply at some point
    /// between <paramref name="from"/> and <paramref name="to"/> (an alert without a time period applies always). Empty when
    /// nothing was fetched yet. In memory and cheap.
    /// </summary>
    IReadOnlyList<LineAlert> GetAlertsForLines(IReadOnlyCollection<string> lines, Instant from, Instant to);
}

/// <param name="Id">Stable id of the alert in the feed; the same notice keeps it while it is edited.</param>
/// <param name="Header">The one-line title, in Polish as published.</param>
/// <param name="Description">The full text (long, with route changes and stop lists); may be null.</param>
/// <param name="Lines">Only the requested lines this alert is about.</param>
/// <param name="Effect">NoService, Detour, SignificantDelays, ... or Other/Unknown (the Warsaw feed always says Other).</param>
public sealed record LineAlert(string Id, string Header, string? Description, IReadOnlyList<string> Lines, string Effect);
