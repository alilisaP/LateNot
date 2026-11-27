using LateNot.Planning.Domain;
using LateNot.Schedule.Contracts;
using NodaTime;

namespace LateNot.Planning.Features.PlanEvent;

internal abstract record PlanOutcome
{
    public sealed record EventNotFound : PlanOutcome;

    public sealed record OriginNotFound : PlanOutcome;

    /// <summary>No explicit origin was given and the user has no default origin.</summary>
    public sealed record NoOrigin : PlanOutcome;

    /// <param name="Leave">Null when no itinerary arrives in time.</param>
    public sealed record Planned(EventForPlanning Event, PlaceInfo Origin, Instant ArriveBy, LeavePlan? Leave) : PlanOutcome;
}

/// <summary>Works out when to leave for an event: resolves the origin, plans arrive-by, picks the best itinerary.</summary>
internal sealed class EventPlanner(IScheduleReader schedule, IJourneyPlanner planner)
{
    public async Task<PlanOutcome> PlanAsync(Guid eventId, Guid? fromPlaceId, CancellationToken ct = default)
    {
        var evt = await schedule.GetEventAsync(eventId, ct);
        if (evt is null) return new PlanOutcome.EventNotFound();

        var settings = await schedule.GetSettingsAsync(ct);

        // Explicit origin wins; otherwise fall back to the user's default (usually home).
        var originId = fromPlaceId ?? settings.DefaultOriginPlaceId;
        if (originId is null) return new PlanOutcome.NoOrigin();

        var origin = await schedule.GetPlaceAsync(originId.Value, ct);
        if (origin is null)
            return fromPlaceId is not null ? new PlanOutcome.OriginNotFound() : new PlanOutcome.NoOrigin();

        var arriveBy = evt.StartUtc - Duration.FromMinutes(evt.ArriveEarlyMinutes);
        var itineraries = await planner.PlanArriveByAsync(new JourneyRequest(
            new GeoPoint(origin.Latitude, origin.Longitude),
            new GeoPoint(evt.Place.Latitude, evt.Place.Longitude),
            arriveBy), ct);

        var leave = LeaveTimeCalculator.Choose(itineraries, Duration.FromMinutes(settings.BufferMinutes), arriveBy);
        return new PlanOutcome.Planned(evt, origin, arriveBy, leave);
    }
}
