using NodaTime;

namespace LateNot.Live.Domain;

/// <param name="Delay">Positive = late, negative = early.</param>
/// <param name="OffRouteMeters">Distance from the line between stops.</param>
/// <param name="NotStarted">Waiting at the first stop for its departure time; Delay is zero.</param>
public sealed record DelayEstimate(Duration Delay, double OffRouteMeters, int SegmentIndex, double Fraction, bool NotStarted = false);

public sealed record DelayOptions
{
    /// <summary>Only segments scheduled within this of the report count; tells the way out from the way back.</summary>
    public Duration WindowTolerance { get; init; } = Duration.FromMinutes(20);

    /// <summary>Maximum distance from the stop-to-stop line.</summary>
    public double MaxOffRouteMeters { get; init; } = 150;

    /// <summary>Within this of the first stop before departure time, a vehicle is waiting, not early.</summary>
    public double AtOriginMeters { get; init; } = 75;
}

/// <summary>
/// Delay from positions: finds where the vehicle is along its trip's stop-to-stop line, reads off when the timetable has a
/// vehicle there and compares with the report time. Good to about a minute (straight lines, constant speed, no dwell).
/// </summary>
public static class DelayEstimator
{
    public static DelayEstimate? Estimate(ScheduledTrip trip, VehiclePosition vehicle, DelayOptions? options = null) =>
        Estimate(trip, vehicle.Timestamp, vehicle.Latitude, vehicle.Longitude, options);

    public static DelayEstimate? Estimate(ScheduledTrip trip, Instant at, double latitude, double longitude, DelayOptions? options = null)
    {
        options ??= new DelayOptions();
        if (trip.StopCount < 2) return null;

        // Metres per degree; longitude shrinks with latitude.
        const double metersPerDegree = 111_195;
        var metersPerLon = metersPerDegree * Math.Cos(latitude * Math.PI / 180);

        var first = trip.StopAt(0);
        if (at <= first.Departure && DistanceMeters(first, latitude, longitude, metersPerLon, metersPerDegree) <= options.AtOriginMeters)
            return new DelayEstimate(Duration.Zero, 0, 0, 0, NotStarted: true);

        (double Distance, DelayEstimate Estimate)? best = null;
        var from = first;
        for (var i = 0; i < trip.StopCount - 1; i++)
        {
            var to = trip.StopAt(i + 1);
            if (at >= from.Departure - options.WindowTolerance && at <= to.Arrival + options.WindowTolerance)
            {
                // The vehicle is the origin; A and B are the segment's ends relative to it.
                var ax = (from.Longitude - longitude) * metersPerLon;
                var ay = (from.Latitude - latitude) * metersPerDegree;
                var bx = (to.Longitude - longitude) * metersPerLon;
                var by = (to.Latitude - latitude) * metersPerDegree;

                var dx = bx - ax;
                var dy = by - ay;
                var lengthSquared = dx * dx + dy * dy;
                var f = lengthSquared == 0 ? 0 : Math.Clamp(-(ax * dx + ay * dy) / lengthSquared, 0, 1);
                var distance = Math.Sqrt(Math.Pow(ax + f * dx, 2) + Math.Pow(ay + f * dy, 2));

                var scheduledHere = from.Departure + (to.Arrival - from.Departure) * f;
                var delay = Duration.FromSeconds(Math.Round((at - scheduledHere).TotalSeconds));
                var candidate = new DelayEstimate(delay, distance, i, f);

                // Prefer the closest segment; among near-equal ones, the better fit in time.
                if (best is null
                    || distance < best.Value.Distance - 1
                    || (Math.Abs(distance - best.Value.Distance) <= 1 && Math.Abs(delay.TotalSeconds) < Math.Abs(best.Value.Estimate.Delay.TotalSeconds)))
                    best = (distance, candidate);
            }
            from = to;
        }

        return best is { } b && b.Distance <= options.MaxOffRouteMeters ? b.Estimate : null;
    }

    private static double DistanceMeters(ScheduledStop stop, double latitude, double longitude, double metersPerLon, double metersPerDegree)
    {
        var dx = (stop.Longitude - longitude) * metersPerLon;
        var dy = (stop.Latitude - latitude) * metersPerDegree;
        return Math.Sqrt(dx * dx + dy * dy);
    }
}
