using NodaTime;

namespace LateNot.Planning.Domain;

public readonly record struct GeoPoint(double Latitude, double Longitude);

public sealed record JourneyRequest(GeoPoint From, GeoPoint To, Instant ArriveBy, int MaxItineraries = 3);

public sealed record DepartAfterRequest(GeoPoint From, GeoPoint To, Instant EarliestDeparture, int MaxItineraries = 3);

public enum LegMode { Walk, Bus, Tram, Subway, Rail, Other }

public sealed record JourneyPlace(string Name, GeoPoint Location, string? StopId);

/// <summary>One leg of an itinerary; Geometry is an encoded polyline (precision 5).</summary>
public sealed record Leg(
    LegMode Mode,
    Instant Start,
    Instant End,
    Instant ScheduledStart,
    JourneyPlace From,
    JourneyPlace To,
    string? RouteShortName,
    string? TripId,
    string? Headsign,
    string? Geometry = null)
{
    public bool IsTransit => Mode != LegMode.Walk;
    public Duration Delay => Start - ScheduledStart;
}

public sealed record Itinerary(
    Instant Start,
    Instant End,
    Duration WalkTime,
    Duration WaitingTime,
    int Transfers,
    IReadOnlyList<Leg> Legs);
