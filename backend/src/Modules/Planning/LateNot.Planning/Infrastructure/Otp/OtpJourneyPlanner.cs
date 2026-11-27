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
    private static readonly string Query = LoadQuery();
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<IReadOnlyList<Itinerary>> PlanArriveByAsync(JourneyRequest request, CancellationToken ct = default)
    {
        var body = new
        {
            query = Query,
            variables = new
            {
                originLat = request.From.Latitude,
                originLon = request.From.Longitude,
                destLat = request.To.Latitude,
                destLon = request.To.Longitude,
                latestArrival = InstantPattern.ExtendedIso.Format(request.ArriveBy),
                first = request.MaxItineraries,
            },
        };

        OtpResponse? response;
        try
        {
            using var httpResponse = await http.PostAsJsonAsync(Endpoint, body, Json, ct);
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

        var itineraries = (response.Data.PlanConnection.Edges ?? []).Select(e => Map(e.Node)).ToList();
        logger.LogDebug("OTP returned {Count} itineraries for arrive-by {ArriveBy}", itineraries.Count, request.ArriveBy);
        return itineraries;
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
            Headsign: l.Headsign);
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

    private static string LoadQuery()
    {
        using var stream = typeof(OtpJourneyPlanner).Assembly.GetManifestResourceStream("PlanArriveBy.graphql")
            ?? throw new InvalidOperationException("Embedded resource PlanArriveBy.graphql is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
