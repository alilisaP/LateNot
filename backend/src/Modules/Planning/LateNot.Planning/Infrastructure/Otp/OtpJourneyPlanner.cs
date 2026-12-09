using System.Net.Http.Json;
using System.Text.Json;
using LateNot.Planning.Domain;
using Microsoft.Extensions.Logging;
using NodaTime;
using NodaTime.Text;

namespace LateNot.Planning.Infrastructure.Otp;

/// <summary>Plans journeys with OpenTripPlanner's GTFS GraphQL API (<c>planConnection</c>).</summary>
internal sealed class OtpJourneyPlanner(HttpClient http, ILogger<OtpJourneyPlanner> logger) : IJourneyPlanner
{
    private const string Endpoint = "otp/gtfs/v1";
    private static readonly string ArriveByQuery = LoadQuery("PlanArriveBy.graphql");
    private static readonly string DepartAfterQuery = LoadQuery("PlanDepartAfter.graphql");
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<Itinerary>> PlanArriveByAsync(JourneyRequest request, CancellationToken ct = default)
    {
        var itineraries = await ExecuteAsync(ArriveByQuery, new
        {
            originLat = request.From.Latitude,
            originLon = request.From.Longitude,
            destLat = request.To.Latitude,
            destLon = request.To.Longitude,
            latestArrival = InstantPattern.ExtendedIso.Format(request.ArriveBy),
            first = request.MaxItineraries,
        }, ct);
        logger.LogDebug("OTP returned {Count} itineraries for arrive-by {ArriveBy}", itineraries.Count, request.ArriveBy);
        return itineraries;
    }

    public async Task<IReadOnlyList<Itinerary>> PlanDepartAfterAsync(DepartAfterRequest request, CancellationToken ct = default)
    {
        var itineraries = await ExecuteAsync(DepartAfterQuery, new
        {
            originLat = request.From.Latitude,
            originLon = request.From.Longitude,
            destLat = request.To.Latitude,
            destLon = request.To.Longitude,
            earliestDeparture = InstantPattern.ExtendedIso.Format(request.EarliestDeparture),
            first = request.MaxItineraries,
        }, ct);
        logger.LogDebug("OTP returned {Count} itineraries departing after {Earliest}", itineraries.Count, request.EarliestDeparture);
        return itineraries;
    }

    private async Task<IReadOnlyList<Itinerary>> ExecuteAsync(string query, object variables, CancellationToken ct)
    {
        OtpResponse? response;
        try
        {
            using var httpResponse = await http.PostAsJsonAsync(Endpoint, new { query, variables }, Json, ct);
            httpResponse.EnsureSuccessStatusCode();
            response = await httpResponse.Content.ReadFromJsonAsync<OtpResponse>(Json, ct);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new JourneyPlanningException($"OpenTripPlanner request failed: {e.Message}", e);
        }

        if (response?.Errors is { Count: > 0 } errors)
            throw new JourneyPlanningException("OpenTripPlanner returned errors: " + string.Join("; ", errors.Select(e => e.Message)));
        if (response?.Data?.PlanConnection is null)
            throw new JourneyPlanningException("OpenTripPlanner response contained no planConnection data.");

        return (response.Data.PlanConnection.Edges ?? []).Select(e => Map(e.Node)).ToList();
    }

    private static Itinerary Map(OtpItinerary i) => new(
        Instant.FromDateTimeOffset(i.Start),
        Instant.FromDateTimeOffset(i.End),
        Duration.FromSeconds(i.WalkTime),
        Duration.FromSeconds(i.WaitingTime),
        i.NumberOfTransfers,
        i.Legs.Select(Map).ToList());

    private static Leg Map(OtpLeg l)
    {
        var scheduledStart = Instant.FromDateTimeOffset(l.Start.ScheduledTime);
        var scheduledEnd = Instant.FromDateTimeOffset(l.End.ScheduledTime);
        return new Leg(
            ParseMode(l.Mode),
            Start: l.Start.Estimated?.Time is { } start ? Instant.FromDateTimeOffset(start) : scheduledStart,
            End: l.End.Estimated?.Time is { } end ? Instant.FromDateTimeOffset(end) : scheduledEnd,
            ScheduledStart: scheduledStart,
            From: Map(l.From),
            To: Map(l.To),
            RouteShortName: l.Route?.ShortName,
            TripId: l.Trip?.GtfsId,
            Headsign: l.Headsign,
            Geometry: string.IsNullOrEmpty(l.LegGeometry?.Points) ? null : l.LegGeometry.Points);
    }

    private static JourneyPlace Map(OtpPlace p) => new(p.Name ?? "", new GeoPoint(p.Lat, p.Lon), p.Stop?.GtfsId);

    private static LegMode ParseMode(string mode) => mode switch
    {
        "WALK" => LegMode.Walk,
        "BUS" => LegMode.Bus,
        "TRAM" => LegMode.Tram,
        "SUBWAY" => LegMode.Subway,
        "RAIL" => LegMode.Rail,
        _ => LegMode.Other,
    };

    private static string LoadQuery(string resourceName)
    {
        using var stream = typeof(OtpJourneyPlanner).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"Embedded resource {resourceName} is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
