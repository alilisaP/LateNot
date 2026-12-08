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
    private (PositionsView View, Dictionary<string, VehiclePosition> ByTrip)? _cache;

    /// <summary>
    /// The live state of a trip, or null when no vehicle reports running it. Accepts OpenTripPlanner's prefixed ids.
    /// A vehicle has one current trip, so a trip that has not started yet is not found: its vehicle may still be on the previous trip.
    /// </summary>
    public TripLiveInfo? Find(string tripId)
    {
        var id = TripId.Parse(tripId);
        if (id is null) return null;
        if (!ByTrip(state.Positions).TryGetValue(id.Full, out var vehicle)) return null;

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

    /// <summary>Every tracked vehicle running a trip of the given line ("17", "L-5"), newest report first.</summary>
    public IReadOnlyList<VehiclePosition> VehiclesOnRoute(string route) =>
        state.Positions.Vehicles
            .Where(v => string.Equals(TripId.Parse(v.TripId)?.Route, route, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(v => v.Timestamp)
            .ToList();

    // The positions view is replaced whole on every poll, so an index built for one view stays valid for exactly that view.
    private Dictionary<string, VehiclePosition> ByTrip(PositionsView view)
    {
        if (_cache is { } cached && ReferenceEquals(cached.View, view)) return cached.ByTrip;

        var map = new Dictionary<string, VehiclePosition>();
        foreach (var v in view.Vehicles)
        {
            if (TripId.Parse(v.TripId) is not { } id) continue;
            if (!map.TryGetValue(id.Full, out var existing) || v.Timestamp > existing.Timestamp) map[id.Full] = v;
        }
        _cache = (view, map);
        return map;
    }
}
