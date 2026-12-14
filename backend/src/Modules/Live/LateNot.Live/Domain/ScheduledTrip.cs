using NodaTime;

namespace LateNot.Live.Domain;

/// <summary>Every stop's position, shared by all trips (a trip stores only an index).</summary>
public sealed class StopTable(string[] ids, double[] latitudes, double[] longitudes)
{
    private readonly Dictionary<string, int> _index = ids.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);

    public int Count => ids.Length;
    public bool TryGetIndex(string stopId, out int index) => _index.TryGetValue(stopId, out index);
    public string IdAt(int index) => ids[index];
    public double LatitudeAt(int index) => latitudes[index];
    public double LongitudeAt(int index) => longitudes[index];
}

/// <summary>One call of a trip: the stop, and arrival/departure in seconds after the service day's start.</summary>
public readonly record struct StopTime(int StopIndex, int ArrivalSeconds, int DepartureSeconds);

public readonly record struct ScheduledStop(string StopId, double Latitude, double Longitude, Instant Arrival, Instant Departure);

/// <summary>The timetable of one trip on one date.</summary>
public sealed class ScheduledTrip(string tripId, string routeId, LocalDate serviceDate, Instant dayStart, StopTable stops, StopTime[] times)
{
    public string TripId { get; } = tripId;
    public string RouteId { get; } = routeId;
    public LocalDate ServiceDate { get; } = serviceDate;
    public int StopCount => times.Length;

    /// <summary>Trips with the same key are run by one vehicle, in departure order.</summary>
    public string BlockKey { get; } = tripId.Contains(':') ? tripId[..tripId.LastIndexOf(':')] : tripId;

    public ScheduledStop StopAt(int i)
    {
        var t = times[i];
        return new ScheduledStop(
            stops.IdAt(t.StopIndex), stops.LatitudeAt(t.StopIndex), stops.LongitudeAt(t.StopIndex),
            dayStart + Duration.FromSeconds(t.ArrivalSeconds), dayStart + Duration.FromSeconds(t.DepartureSeconds));
    }

    public Instant FirstDeparture => StopAt(0).Departure;
    public Instant LastArrival => StopAt(StopCount - 1).Arrival;
}
