using System.Net;
using System.Text.Json;
using LateNot.Planning.Domain;
using LateNot.Planning.Infrastructure.Otp;
using Microsoft.Extensions.Logging.Abstractions;
using NodaTime;
using NodaTime.Text;

namespace LateNot.Planning.Tests;

public class OtpJourneyPlannerTests
{
    private static readonly JourneyRequest Request = new(
        From: new GeoPoint(52.1520, 21.0340),
        To: new GeoPoint(52.2226, 21.0100),
        ArriveBy: Instant.FromUtc(2026, 11, 24, 9, 15)); // 10:15 in Warsaw (CET)

    private static (OtpJourneyPlanner Planner, StubHttpHandler Handler) Create(string json, HttpStatusCode status = HttpStatusCode.OK)
    {
        var handler = new StubHttpHandler(status, json);
        var http = new HttpClient(handler) { BaseAddress = new Uri("http://otp.test/") };
        return (new OtpJourneyPlanner(http, NullLogger<OtpJourneyPlanner>.Instance), handler);
    }

    private static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    [Fact]
    public async Task Maps_recorded_otp_response_to_itineraries()
    {
        var (planner, _) = Create(Fixture("arrive-by-ursynow-pjatk.json"));

        var itineraries = await planner.PlanArriveByAsync(Request);

        Assert.Equal(3, itineraries.Count);
        var best = itineraries[0];
        Assert.Equal(Instant.FromUtc(2026, 11, 24, 8, 35), best.Start);   // 09:35 +01:00
        Assert.Equal(Instant.FromUtc(2026, 11, 24, 9, 14, 36), best.End);
        Assert.Equal(Duration.FromSeconds(1446), best.WalkTime);
        Assert.Equal(0, best.Transfers);
        Assert.All(itineraries, i => Assert.True(i.End <= Request.ArriveBy));
    }

    [Fact]
    public async Task Maps_legs_with_modes_route_trip_and_stops()
    {
        var (planner, _) = Create(Fixture("arrive-by-ursynow-pjatk.json"));

        var legs = (await planner.PlanArriveByAsync(Request))[0].Legs;

        Assert.Equal([LegMode.Walk, LegMode.Subway, LegMode.Walk], legs.Select(l => l.Mode));
        var metro = legs[1];
        Assert.True(metro.IsTransit);
        Assert.Equal("M1", metro.RouteShortName);
        Assert.Equal("1:M1:PcM:MLO", metro.TripId);
        Assert.Equal("Stokłosy", metro.From.Name);
        Assert.NotNull(metro.From.StopId);
        Assert.Equal(Duration.Zero, metro.Delay); // no real-time data in the fixture
        Assert.False(legs[0].IsTransit);
        Assert.Null(legs[0].RouteShortName);
        Assert.Null(legs[0].TripId);
    }

    [Fact]
    public async Task Sends_an_arrive_by_request_with_utc_arrival_and_coordinates()
    {
        var (planner, handler) = Create("""{"data":{"planConnection":{"edges":[]}}}""");

        await planner.PlanArriveByAsync(Request with { MaxItineraries = 2 });

        Assert.Equal("http://otp.test/otp/gtfs/v1", handler.LastRequestUri!.ToString());
        using var doc = JsonDocument.Parse(handler.LastRequestBody!);
        var variables = doc.RootElement.GetProperty("variables");
        Assert.Equal("2026-11-24T09:15:00Z", variables.GetProperty("latestArrival").GetString());
        Assert.Equal(2, variables.GetProperty("first").GetInt32());
        Assert.Equal(52.1520, variables.GetProperty("originLat").GetDouble());
        Assert.Equal(21.0100, variables.GetProperty("destLon").GetDouble());
        Assert.Contains("latestArrival", doc.RootElement.GetProperty("query").GetString());
    }

    [Fact]
    public async Task Uses_realtime_times_when_the_vehicle_is_delayed()
    {
        var json = """
        {"data":{"planConnection":{"edges":[{"node":{
          "start":"2026-11-24T09:35:00+01:00","end":"2026-11-24T10:14:00+01:00","duration":2340,"walkTime":600,"waitingTime":0,"numberOfTransfers":0,
          "legs":[{"mode":"TRAM","headsign":"Wilanów","route":{"shortName":"17"},"trip":{"gtfsId":"1:17:x"},
            "start":{"scheduledTime":"2026-11-24T09:40:00+01:00","estimated":{"time":"2026-11-24T09:48:00+01:00"}},
            "end":{"scheduledTime":"2026-11-24T10:00:00+01:00","estimated":{"time":"2026-11-24T10:08:00+01:00"}},
            "from":{"name":"A","lat":52.1,"lon":21.0,"stop":{"gtfsId":"1:A"}},
            "to":{"name":"B","lat":52.2,"lon":21.0,"stop":null}}]}}]}}}
        """;
        var (planner, _) = Create(json);

        var leg = (await planner.PlanArriveByAsync(Request)).Single().Legs.Single();

        Assert.Equal(LegMode.Tram, leg.Mode);
        Assert.Equal(Duration.FromMinutes(8), leg.Delay);
        Assert.Equal(Instant.FromUtc(2026, 11, 24, 8, 48), leg.Start);
        Assert.Equal("Wilanów", leg.Headsign);
        Assert.Null(leg.To.StopId);
    }

    [Fact]
    public async Task Keeps_each_legs_line_for_drawing_on_a_map()
    {
        var json = """
        {"data":{"planConnection":{"edges":[{"node":{
          "start":"2026-11-24T09:35:00+01:00","end":"2026-11-24T10:14:00+01:00","duration":2340,"walkTime":600,"waitingTime":0,"numberOfTransfers":0,
          "legs":[
            {"mode":"WALK","start":{"scheduledTime":"2026-11-24T09:35:00+01:00"},"end":{"scheduledTime":"2026-11-24T09:40:00+01:00"},
             "from":{"name":"A","lat":52.1,"lon":21.0,"stop":null},"to":{"name":"B","lat":52.2,"lon":21.0,"stop":{"gtfsId":"1:B"}},
             "legGeometry":{"points":"_p~iF~ps|U_ulLnnqC"}},
            {"mode":"TRAM","route":{"shortName":"17"},"trip":{"gtfsId":"1:17:x"},
             "start":{"scheduledTime":"2026-11-24T09:40:00+01:00"},"end":{"scheduledTime":"2026-11-24T10:00:00+01:00"},
             "from":{"name":"B","lat":52.2,"lon":21.0,"stop":{"gtfsId":"1:B"}},"to":{"name":"C","lat":52.3,"lon":21.0,"stop":{"gtfsId":"1:C"}},
             "legGeometry":{"points":""}}]}}]}}}
        """;
        var (planner, _) = Create(json);

        var legs = (await planner.PlanArriveByAsync(Request)).Single().Legs;

        Assert.Equal("_p~iF~ps|U_ulLnnqC", legs[0].Geometry);
        Assert.Null(legs[1].Geometry); // empty means no line, not a line of nothing
    }

    [Fact]
    public async Task Asks_otp_for_the_leg_geometry_in_both_queries()
    {
        var (planner, handler) = Create("""{"data":{"planConnection":{"edges":[]}}}""");

        await planner.PlanArriveByAsync(Request);
        Assert.Contains("legGeometry", handler.LastRequestBody!);
        await planner.PlanDepartAfterAsync(new DepartAfterRequest(Request.From, Request.To, Request.ArriveBy));
        Assert.Contains("legGeometry", handler.LastRequestBody!);
    }

    [Fact]
    public async Task Returns_empty_list_when_no_route_exists()
    {
        var (planner, _) = Create("""{"data":{"planConnection":{"edges":[]}}}""");

        Assert.Empty(await planner.PlanArriveByAsync(Request));
    }

    [Fact]
    public async Task Graphql_errors_become_a_planning_exception()
    {
        var (planner, _) = Create("""{"errors":[{"message":"Validation error: unknown field"}],"data":null}""");

        var ex = await Assert.ThrowsAsync<JourneyPlanningException>(() => planner.PlanArriveByAsync(Request));
        Assert.Contains("unknown field", ex.Message);
    }

    [Fact]
    public async Task Http_failure_becomes_a_planning_exception()
    {
        var (planner, _) = Create("boom", HttpStatusCode.InternalServerError);

        await Assert.ThrowsAsync<JourneyPlanningException>(() => planner.PlanArriveByAsync(Request));
    }

    [Fact]
    public async Task Malformed_json_becomes_a_planning_exception()
    {
        var (planner, _) = Create("<html>not json</html>");

        await Assert.ThrowsAsync<JourneyPlanningException>(() => planner.PlanArriveByAsync(Request));
    }

    [Fact]
    public async Task Missing_data_becomes_a_planning_exception()
    {
        var (planner, _) = Create("{}");

        await Assert.ThrowsAsync<JourneyPlanningException>(() => planner.PlanArriveByAsync(Request));
    }

    [Fact]
    public async Task Depart_after_sends_the_earliest_departure_query_and_maps_the_same_response_shape()
    {
        var (planner, handler) = Create(Fixture("arrive-by-ursynow-pjatk.json"));
        var earliest = Instant.FromUtc(2026, 11, 24, 8, 40);

        var itineraries = await planner.PlanDepartAfterAsync(new DepartAfterRequest(Request.From, Request.To, earliest, MaxItineraries: 4));

        Assert.Equal(3, itineraries.Count);
        using var doc = JsonDocument.Parse(handler.LastRequestBody!);
        var root = doc.RootElement;
        Assert.Contains("earliestDeparture", root.GetProperty("query").GetString());
        Assert.DoesNotContain("latestArrival", root.GetProperty("query").GetString());
        var variables = root.GetProperty("variables");
        Assert.Equal(4, variables.GetProperty("first").GetInt32());
        Assert.Equal(earliest, InstantPattern.ExtendedIso.Parse(variables.GetProperty("earliestDeparture").GetString()!).Value);
    }

    [Fact]
    public async Task Depart_after_reports_planner_errors_as_planning_exceptions()
    {
        var (planner, _) = Create("{}", HttpStatusCode.InternalServerError);

        await Assert.ThrowsAsync<JourneyPlanningException>(() =>
            planner.PlanDepartAfterAsync(new DepartAfterRequest(Request.From, Request.To, Request.ArriveBy)));
    }
}
