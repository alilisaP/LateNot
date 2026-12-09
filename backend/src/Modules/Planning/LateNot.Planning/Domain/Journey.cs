using NodaTime;

namespace LateNot.Planning.Domain;

public readonly record struct GeoPoint(double Latitude, double Longitude);

/// <summary>Ask for itineraries that reach <see cref="To"/> no later than <see cref="ArriveBy"/>.</summary>
public sealed record JourneyRequest(GeoPoint From, GeoPoint To, Instant ArriveBy, int MaxItineraries = 3);

/// <summary>Ask for itineraries that leave <see cref="From"/> no earlier than <see cref="EarliestDeparture"/>.</summary>
public sealed record DepartAfterRequest(GeoPoint From, GeoPoint To, Instant EarliestDeparture, int MaxItineraries = 3);

public enum LegMode { Walk, Bus, Tram, Subway, Rail, Other }

public sealed record JourneyPlace(string Name, GeoPoint Location, string? StopId);

/// <summary>
/// One leg of an itinerary. <see cref="Start"/>/<see cref="End"/> are the expected times (real-time when known).
/// <see cref="Geometry"/> is the path the leg follows as an encoded polyline (precision 5), for drawing it on a map.
/// </summary>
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
