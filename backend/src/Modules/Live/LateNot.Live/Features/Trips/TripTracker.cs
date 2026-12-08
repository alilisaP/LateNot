using LateNot.Live.Domain;
using LateNot.Live.Features.Polling;
using NodaTime;

namespace LateNot.Live.Features.Trips;

public enum DelayState
{
    /// <summary>The vehicle was matched to the timetable and its delay worked out.</summary>
    Estimated,

    /// <summary>A vehicle runs this trip, but the loaded timetables do not have it (not loaded yet, or a stale file).</summary>
    ScheduleUnknown,

    /// <summary>
    /// No vehicle runs this trip yet, but the one that will is still busy with an earlier trip of its block. Its delay there is
    /// carried over, less the layover time between the trips (a late vehicle makes up some at the terminus).
    /// </summary>
    Projected,

    /// <summary>The vehicle is waiting at the first stop for its departure time. Its delay is reported as zero: it cannot leave earlier than scheduled.</summary>
    NotStarted,

    /// <summary>The timetable has the trip, but the vehicle is not on its route (or hours away from its schedule).</summary>
    OffRoute,
}

/// <param name="ReportAge">How old the vehicle's last position is right now.</param>
public sealed record TripLiveInfo(
    string TripId,
    string RouteId,
    VehiclePosition Vehicle,
    DelayState State,
    Duration? Delay,
    double? OffRouteMeters,
    Duration ReportAge);

/// <summary>Where is the vehicle running a given trip, and how late is it? Joins the live positions with the static timetables.</summary>
public sealed class TripTracker(LiveState state, ScheduleIndexHolder schedule, IClock clock)
{
    private (PositionsView View, Dictionary<string, VehiclePosition> ByTrip, Dictionary<string, VehiclePosition> ByBlock)? _cache;

    /// <summary>
    /// The live state of a trip, or null when no vehicle reports running it. Accepts OpenTripPlanner's prefixed ids.
    /// A vehicle has one current trip, so a trip that has not started yet is not found: its vehicle may still be on the previous trip.
    /// </summary>
    public TripLiveInfo? Find(string tripId)
    {
        var id = TripId.Parse(tripId);
        if (id is null) return null;
        var view = state.Positions;
        if (!Index(view).ByTrip.TryGetValue(id.Full, out var vehicle)) return ProjectFromBlock(id, view);

        var age = clock.GetCurrentInstant() - vehicle.Timestamp;
        var trip = schedule.Index.Find(id.Full);
        if (trip is null)
            return new TripLiveInfo(id.Full, id.Route, vehicle, DelayState.ScheduleUnknown, null, null, age);

        var estimate = DelayEstimator.Estimate(trip, vehicle);
        return estimate is null
            ? new TripLiveInfo(id.Full, id.Route, vehicle, DelayState.OffRoute, null, null, age)
            : new TripLiveInfo(id.Full, id.Route, vehicle, estimate.NotStarted ? DelayState.NotStarted : DelayState.Estimated,
                estimate.Delay, estimate.OffRouteMeters, age);
    }

    /// <summary>
    /// The trip has no vehicle of its own yet. Its vehicle is the one running an earlier trip of the same block: take that
    /// vehicle's delay now and carry it over to this trip (<see cref="BlockDelayProjector"/>). Null when there is no such vehicle,
    /// the timetable does not have the trips, or the vehicle's own delay cannot be told.
    /// </summary>
    private TripLiveInfo? ProjectFromBlock(TripId id, PositionsView view)
    {
        var index = schedule.Index;
        var target = index.Find(id.Full);
        if (target is null || !Index(view).ByBlock.TryGetValue(target.BlockKey, out var vehicle)) return null;

        var current = TripId.Parse(vehicle.TripId)?.Full is { } currentId ? index.Find(currentId) : null;
        if (current is null || DelayEstimator.Estimate(current, vehicle) is not { } now) return null;

        var block = index.Block(target.BlockKey);
        var projected = BlockDelayProjector.Project(
            block, IndexOf(block, current), IndexOf(block, target), now.NotStarted ? Duration.Zero : now.Delay, vehicle.Timestamp);
        if (projected is null) return null;

        return new TripLiveInfo(id.Full, id.Route, vehicle, DelayState.Projected, projected, null, clock.GetCurrentInstant() - vehicle.Timestamp);
    }

    private static int IndexOf(IReadOnlyList<ScheduledTrip> block, ScheduledTrip trip)
    {
        for (var i = 0; i < block.Count; i++)
            if (ReferenceEquals(block[i], trip) || block[i].TripId == trip.TripId) return i;
        return -1;
    }

    /// <summary>Every tracked vehicle running a trip of the given line ("17", "L-5"), newest report first.</summary>
    public IReadOnlyList<VehiclePosition> VehiclesOnRoute(string route) =>
        state.Positions.Vehicles
            .Where(v => string.Equals(TripId.Parse(v.TripId)?.Route, route, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(v => v.Timestamp)
            .ToList();

    // The positions view is replaced whole on every poll, so an index built for one view stays valid for exactly that view.
    private (Dictionary<string, VehiclePosition> ByTrip, Dictionary<string, VehiclePosition> ByBlock) Index(PositionsView view)
    {
        if (_cache is { } cached && ReferenceEquals(cached.View, view)) return (cached.ByTrip, cached.ByBlock);

        var byTrip = new Dictionary<string, VehiclePosition>();
        var byBlock = new Dictionary<string, VehiclePosition>();
        foreach (var v in view.Vehicles)
        {
            if (TripId.Parse(v.TripId) is not { } id) continue;
            if (!byTrip.TryGetValue(id.Full, out var existing) || v.Timestamp > existing.Timestamp) byTrip[id.Full] = v;
            if (!byBlock.TryGetValue(id.BlockKey, out var inBlock) || v.Timestamp > inBlock.Timestamp) byBlock[id.BlockKey] = v;
        }
        _cache = (view, byTrip, byBlock);
        return (byTrip, byBlock);
    }
}
