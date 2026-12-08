using LateNot.Live.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using NodaTime;

namespace LateNot.Live.Features.Trips;

public sealed record VehicleResponse(string VehicleId, string? TripId, string? Route, double Latitude, double Longitude, float? Bearing, Instant Timestamp);

public sealed record TripLiveResponse(
    string TripId,
    string Route,
    VehicleResponse Vehicle,
    string State,
    int? DelaySeconds,
    int? OffRouteMeters,
    int ReportAgeSeconds);

internal static class TripEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        // The trip id contains colons ("2026-12-08:15:PcS:3:1919"), which is fine in a path segment.
        app.MapGet("/live/trips/{tripId}", (string tripId, TripTracker tracker) =>
        {
            if (TripId.Parse(tripId) is null)
                return Results.Problem($"'{tripId}' is not a dated Warsaw trip id such as 2026-12-08:15:PcS:3:1919.", statusCode: StatusCodes.Status400BadRequest);

            return tracker.Find(tripId) is { } info
                ? Results.Ok(new TripLiveResponse(
                    info.TripId, info.RouteId, ToResponse(info.Vehicle), info.State.ToString(),
                    info.Delay is { } d ? (int)d.TotalSeconds : null,
                    info.OffRouteMeters is { } m ? (int)Math.Round(m) : null,
                    (int)info.ReportAge.TotalSeconds))
                : Results.NotFound();
        });

        app.MapGet("/live/vehicles", (string route, TripTracker tracker) =>
            Results.Ok(tracker.VehiclesOnRoute(route).Select(ToResponse)));
    }

    private static VehicleResponse ToResponse(VehiclePosition v) =>
        new(v.VehicleId, v.TripId, TripId.Parse(v.TripId)?.Route, v.Latitude, v.Longitude, v.Bearing, v.Timestamp);
}
