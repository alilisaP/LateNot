using NodaTime;

namespace LateNot.Live.Domain;

/// <summary>Where a vehicle was at Timestamp, as reported (before cleaning).</summary>
/// <param name="TripId">GTFS trip id, e.g. <c>2026-12-08:15:PcS:3:1919</c>; null or unknown when the data does not match.</param>
/// <param name="RouteId">Empty in the Warsaw feed; the line is the second part of TripId.</param>
/// <param name="Label">Fleet number, not the line.</param>
public sealed record VehiclePosition(
    string VehicleId,
    string? TripId,
    string? RouteId,
    string? Label,
    double Latitude,
    double Longitude,
    Instant Timestamp,
    float? Bearing = null);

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

/// <summary>A disruption notice; no ActivePeriods means "now, until withdrawn".</summary>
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
    /// <summary>Whether the alert applies at now.</summary>
    public bool IsActiveAt(Instant now) =>
        ActivePeriods.Count == 0 || ActivePeriods.Any(p => (p.Start is null || p.Start <= now) && (p.End is null || now < p.End));

    /// <summary>Whether the alert applies at any moment of [from, to].</summary>
    public bool IsActiveDuring(Instant from, Instant to) =>
        ActivePeriods.Count == 0 || ActivePeriods.Any(p => (p.Start is null || p.Start <= to) && (p.End is null || from < p.End));

    public bool Affects(IReadOnlySet<string> routeIds, IReadOnlySet<string> stopIds, IReadOnlySet<string> tripIds) =>
        RouteIds.Any(routeIds.Contains) || StopIds.Any(stopIds.Contains) || TripIds.Any(tripIds.Contains);
}

public sealed record AlertPeriod(Instant? Start, Instant? End);

public sealed record AlertsSnapshot(Instant FeedTime, IReadOnlyList<ServiceAlert> Alerts);
