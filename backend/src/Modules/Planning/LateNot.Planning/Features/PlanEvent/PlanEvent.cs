using LateNot.Planning.Domain;
using LateNot.Schedule.Contracts;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using NodaTime;

namespace LateNot.Planning.Features.PlanEvent;

public sealed record PlanResponse(
    Guid EventId,
    string EventTitle,
    DateTimeOffset EventStart,
    DateTimeOffset ArriveBy,
    PlaceResponse Origin,
    PlaceResponse Destination,
    LeaveResponse? Leave,
    ChainResponse? Chain = null,
    IReadOnlyList<LeaveResponse>? Options = null);

/// <summary>Present when the journey starts at the previous event instead of the default origin.</summary>
/// <param name="StayPut">The previous event is at the same place: nothing to travel.</param>
public sealed record ChainResponse(string PreviousTitle, DateTimeOffset PreviousEndsAt, bool StayPut);

public sealed record PlaceResponse(Guid Id, string Name, double? Latitude = null, double? Longitude = null);

public sealed record PointResponse(double Latitude, double Longitude);

public sealed record LeaveResponse(
    DateTimeOffset LeaveAt,
    DateTimeOffset FirstDeparture,
    DateTimeOffset ArrivesAt,
    int WalkToStopMinutes,
    int BufferMinutes,
    int SlackMinutes,
    int Transfers,
    IReadOnlyList<LegResponse> Legs);

public sealed record LegResponse(
    string Mode,
    DateTimeOffset Start,
    DateTimeOffset End,
    string From,
    string To,
    string? Route,
    string? Headsign,
    string? Geometry = null,
    PointResponse? FromPoint = null,
    PointResponse? ToPoint = null);

internal static class PlanEventEndpoint
{
    public static void Map(IEndpointRouteBuilder app) => app.MapGet("/events/{id:guid}/plan", Handle);

    private static async Task<IResult> Handle(
        Guid id, Guid? fromPlaceId, DateTimeOffset? at, EventPlanner planner, CancellationToken ct)
    {
        PlanOutcome outcome;
        try
        {
            outcome = await planner.PlanAsync(id, fromPlaceId, at is { } start ? Instant.FromDateTimeOffset(start) : null, ct: ct);
        }
        catch (JourneyPlanningException)
        {
            return Results.Problem(title: "Journey planner unavailable.", statusCode: StatusCodes.Status502BadGateway);
        }

        return outcome switch
        {
            PlanOutcome.EventNotFound => Results.Problem(title: "Event not found.", statusCode: StatusCodes.Status404NotFound),
            PlanOutcome.OriginNotFound => Results.Problem(title: "Origin place not found.", statusCode: StatusCodes.Status404NotFound),
            PlanOutcome.NoOrigin => Results.Problem(
                title: "No origin to start from.",
                detail: "Pass fromPlaceId, or set a default origin with PUT /settings.",
                statusCode: StatusCodes.Status422UnprocessableEntity),
            PlanOutcome.Planned planned => Results.Ok(ToResponse(planned)),
            _ => throw new InvalidOperationException($"Unhandled outcome {outcome.GetType().Name}."),
        };
    }

    private static PlanResponse ToResponse(PlanOutcome.Planned p)
    {
        var zone = DateTimeZoneProviders.Tzdb.GetZoneOrNull(p.Event.TimeZoneId) ?? DateTimeZone.Utc;
        return new PlanResponse(
            p.Event.Id, p.Event.Title, Local(p.Event.StartUtc, zone), Local(p.ArriveBy, zone),
            new PlaceResponse(p.Origin.Id, p.Origin.Name, p.Origin.Latitude, p.Origin.Longitude),
            new PlaceResponse(p.Event.Place.Id, p.Event.Place.Name, p.Event.Place.Latitude, p.Event.Place.Longitude),
            p.Leave is null ? null : ToResponse(p.Leave, zone, p.Origin.Name, p.Event.Place.Name),
            p.Chain is { } c ? new ChainResponse(c.PreviousTitle, Local(c.EndsAt, zone), c.StayPut) : null,
            p.Options.Select(o => ToResponse(o, zone, p.Origin.Name, p.Event.Place.Name)).ToList());
    }

    private static LeaveResponse ToResponse(LeavePlan l, DateTimeZone zone, string originName, string destinationName) => new(
        Local(l.LeaveAt, zone),
        Local(l.FirstDeparture, zone),
        Local(l.Itinerary.End, zone),
        Minutes(l.WalkToStop), Minutes(l.Buffer), Minutes(l.Slack),
        l.Itinerary.Transfers,
        l.Itinerary.Legs.Select((leg, i) => new LegResponse(
            leg.Mode.ToString(), Local(leg.Start, zone), Local(leg.End, zone),
            i == 0 && leg.From.StopId is null ? originName : leg.From.Name,
            i == l.Itinerary.Legs.Count - 1 && leg.To.StopId is null ? destinationName : leg.To.Name,
            leg.RouteShortName, leg.Headsign, leg.Geometry,
            new PointResponse(leg.From.Location.Latitude, leg.From.Location.Longitude),
            new PointResponse(leg.To.Location.Latitude, leg.To.Location.Longitude))).ToList());

    private static DateTimeOffset Local(Instant instant, DateTimeZone zone) => instant.InZone(zone).ToDateTimeOffset();

    private static int Minutes(Duration d) => (int)Math.Round(d.TotalMinutes);
}
