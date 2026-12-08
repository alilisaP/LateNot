using LateNot.Live.Contracts;
using LateNot.Live.Domain;
using LateNot.Live.Features.Polling;
using NodaTime;

namespace LateNot.Live.Features.Trips;

/// <summary>Implements the Live contract for alerts on top of the polled feed.</summary>
internal sealed class LiveAlerts(LiveState state) : ILiveAlerts
{
    public IReadOnlyList<LineAlert> GetAlertsForLines(IReadOnlyCollection<string> lines, Instant from, Instant to) =>
        AlertMatcher.ForLines(state.Alerts.Alerts, lines, from, to)
            .Select(m => new LineAlert(m.Alert.Id, TitleOf(m.Alert), m.Alert.Description, m.Lines, m.Alert.Effect.ToString()))
            .ToList();

    /// <summary>Some alerts have no header; fall back to the first line of the text so a message is never an empty bullet.</summary>
    private static string TitleOf(ServiceAlert alert)
    {
        if (!string.IsNullOrWhiteSpace(alert.Header)) return alert.Header.Trim();
        var first = alert.Description?.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).FirstOrDefault();
        return string.IsNullOrWhiteSpace(first) ? "Service change" : first;
    }
}
