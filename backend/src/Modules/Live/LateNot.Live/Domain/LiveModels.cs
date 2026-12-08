using NodaTime;

namespace LateNot.Live.Domain;

/// <summary>Where one vehicle was at <see cref="Timestamp"/>, as reported by the feed (before any cleaning).</summary>
/// <param name="VehicleId">Stable id of the vehicle (fleet number), the key for de-duplication and tracking.</param>
/// <param name="TripId">
/// GTFS trip it claims to run, in the static feed's format (<c>2026-12-08:15:PcS:3:1919</c>: service date, route, service, block,
/// start time); null or not in the static GTFS when the City Hall data does not match.
/// </param>
/// <param name="RouteId">GTFS route (line) id. The Warsaw feed leaves it empty; the line is the second part of <see cref="TripId"/>.</param>
/// <param name="Label">The vehicle's fleet number (e.g. "1462"), not the line.</param>
public sealed record VehiclePosition(
    string VehicleId,
    string? TripId,
    string? RouteId,
    string? Label,
    double Latitude,
    double Longitude,
    Instant Timestamp,
    float? Bearing = null);

/// <summary>One parsed vehicle-positions feed: the feed's own time and every entity it contained.</summary>
public sealed record PositionsSnapshot(Instant FeedTime, IReadOnlyList<VehiclePosition> Positions);

public enum AlertEffect
{
    Unknown,
    NoService,
    ReducedService,
    SignificantDelays,
    Detour,
    AdditionalService,
    ModifiedService,
    StopMoved,
    Other,
}

/// <summary>A disruption notice from the GTFS-Realtime alerts feed.</summary>
/// <param name="ActivePeriods">When it applies; an empty list means "now, until withdrawn".</param>
public sealed record ServiceAlert(
    string Id,
    AlertEffect Effect,
    string Header,
    string? Description,
    IReadOnlyList<AlertPeriod> ActivePeriods,
    IReadOnlyList<string> RouteIds,
    IReadOnlyList<string> StopIds,
    IReadOnlyList<string> TripIds)
{
    /// <summary>Whether the alert applies at <paramref name="now"/> (an open-ended period or none at all counts as active).</summary>
    public bool IsActiveAt(Instant now) =>
        ActivePeriods.Count == 0 || ActivePeriods.Any(p => (p.Start is null || p.Start <= now) && (p.End is null || now < p.End));

    /// <summary>Whether the alert applies at any moment of [<paramref name="from"/>, <paramref name="to"/>].</summary>
    public bool IsActiveDuring(Instant from, Instant to) =>
        ActivePeriods.Count == 0 || ActivePeriods.Any(p => (p.Start is null || p.Start <= to) && (p.End is null || from < p.End));

    /// <summary>Whether the alert mentions any of the given routes, stops or trips.</summary>
    public bool Affects(IReadOnlySet<string> routeIds, IReadOnlySet<string> stopIds, IReadOnlySet<string> tripIds) =>
        RouteIds.Any(routeIds.Contains) || StopIds.Any(stopIds.Contains) || TripIds.Any(tripIds.Contains);
}

public sealed record AlertPeriod(Instant? Start, Instant? End);

public sealed record AlertsSnapshot(Instant FeedTime, IReadOnlyList<ServiceAlert> Alerts);
