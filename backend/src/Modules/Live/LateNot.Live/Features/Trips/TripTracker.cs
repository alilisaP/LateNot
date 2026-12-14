using LateNot.Live.Domain;
using LateNot.Live.Features.Polling;
using NodaTime;

namespace LateNot.Live.Features.Trips;

public enum DelayState
{
    /// <summary>Matched to the timetable, delay worked out.</summary>
    Estimated,

    /// <summary>A vehicle runs this trip but the loaded timetables lack it.</summary>
    ScheduleUnknown,

    /// <summary>No vehicle runs this trip yet: its delay is carried over from the vehicle's earlier trip, less the layover.</summary>
    Projected,

    /// <summary>Waiting at the first stop; delay is zero.</summary>
    NotStarted,

    /// <summary>The vehicle is off its route or hours from its schedule.</summary>
    OffRoute,
}

public sealed record TripLiveInfo(
    string TripId,
    string RouteId,
    VehiclePosition Vehicle,
    DelayState State,
    Duration? Delay,
    double? OffRouteMeters,
    Duration ReportAge);

/// <summary>Joins live positions with the static timetables.</summary>
public sealed class TripTracker(LiveState state, ScheduleIndexHolder schedule, IClock clock)
{
    private (PositionsView View, Dictionary<string, VehiclePosition> ByTrip, Dictionary<string, VehiclePosition> ByBlock)? _cache;

    /// <summary>The live state of a trip; null when no vehicle reports it (a trip not yet started is not found).</summary>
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

    /// <summary>A trip with no vehicle of its own: the delay of its block's vehicle on an earlier trip (<see cref="BlockDelayProjector"/>).</summary>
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

    /// <summary>Tracked vehicles running a trip of the line, newest report first.</summary>
    public IReadOnlyList<VehiclePosition> VehiclesOnRoute(string route) =>
        state.Positions.Vehicles
            .Where(v => string.Equals(TripId.Parse(v.TripId)?.Route, route, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(v => v.Timestamp)
            .ToList();

    // A view is replaced whole per poll, so an index built for it stays valid for exactly that view.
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
