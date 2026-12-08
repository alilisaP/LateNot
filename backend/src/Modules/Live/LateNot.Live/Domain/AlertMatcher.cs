using NodaTime;

namespace LateNot.Live.Domain;

public static class AlertMatcher
{
    /// <summary>
    /// The alerts about any of <paramref name="lines"/> that apply during the journey, each with the requested lines it names
    /// (line ids are compared ignoring case: "l21" matches "L21"). Order of the feed is kept.
    /// </summary>
    public static IReadOnlyList<(ServiceAlert Alert, IReadOnlyList<string> Lines)> ForLines(
        IEnumerable<ServiceAlert> alerts, IReadOnlyCollection<string> lines, Instant from, Instant to)
    {
        var wanted = lines.Where(l => !string.IsNullOrWhiteSpace(l)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (wanted.Count == 0) return [];

        var result = new List<(ServiceAlert, IReadOnlyList<string>)>();
        foreach (var alert in alerts)
        {
            if (!alert.IsActiveDuring(from, to)) continue;
            var hit = alert.RouteIds.Where(wanted.Contains).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (hit.Count > 0) result.Add((alert, hit));
        }
        return result;
    }
}
