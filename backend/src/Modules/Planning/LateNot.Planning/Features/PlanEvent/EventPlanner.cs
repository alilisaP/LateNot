using LateNot.Planning.Domain;
using LateNot.Schedule.Contracts;
using Microsoft.Extensions.Logging;
using NodaTime;

namespace LateNot.Planning.Features.PlanEvent;

internal abstract record PlanOutcome
{
    public sealed record EventNotFound : PlanOutcome;

    public sealed record OriginNotFound : PlanOutcome;

    /// <summary>No explicit origin was given and the user has no default origin.</summary>
    public sealed record NoOrigin : PlanOutcome;

    /// <param name="Options">Every itinerary that arrives in time, recommended first. Empty when none does.</param>
    public sealed record Planned(
        EventForPlanning Event, PlaceInfo Origin, Instant ArriveBy, IReadOnlyList<LeavePlan> Options) : PlanOutcome
    {
        /// <summary>The recommended plan; null when no itinerary arrives in time.</summary>
        public LeavePlan? Leave => Options.Count == 0 ? null : Options[0];
    }
}

/// <summary>Works out when to leave for an event: resolves the origin, plans arrive-by, picks the best itinerary.</summary>
internal sealed class EventPlanner(IScheduleReader schedule, IJourneyPlanner planner, ILogger<EventPlanner>? logger = null)
{
    public async Task<PlanOutcome> PlanAsync(Guid eventId, Guid? fromPlaceId, CancellationToken ct = default)
    {
        var evt = await schedule.GetEventAsync(eventId, ct);
        if (evt is null) return new PlanOutcome.EventNotFound();

        var settings = await schedule.GetSettingsAsync(ct);

        // Explicit origin wins; otherwise fall back to the user's default.
        var originId = fromPlaceId ?? settings.DefaultOriginPlaceId;
        if (originId is null) return new PlanOutcome.NoOrigin();

        var origin = await schedule.GetPlaceAsync(originId.Value, ct);
        if (origin is null)
            return fromPlaceId is not null ? new PlanOutcome.OriginNotFound() : new PlanOutcome.NoOrigin();

        var arriveBy = evt.StartUtc - Duration.FromMinutes(evt.ArriveEarlyMinutes);
        var itineraries = await planner.PlanArriveByAsync(new JourneyRequest(
            new GeoPoint(origin.Latitude, origin.Longitude),
            new GeoPoint(evt.Place.Latitude, evt.Place.Longitude),
            arriveBy, MaxItineraries: 5), ct);

        var options = LeaveTimeCalculator.Rank(itineraries, Duration.FromMinutes(settings.BufferMinutes), arriveBy);
        return new PlanOutcome.Planned(evt, origin, arriveBy, options);
    }

    /// <summary>
    /// What to take if the recommended trip's first vehicle is missed: the first trip whose first vehicle leaves later.
    /// Best-effort: returns null when there is none, the trip is walk-only, or the planner fails (the main plan is
    /// unaffected). The result may arrive after the deadline, which is exactly what the user wants to know.
    /// </summary>
    public async Task<Itinerary?> FindFallbackAsync(PlanOutcome.Planned planned, CancellationToken ct = default)
    {
        if (planned.Leave is not { } chosen) return null;
        var chosenRide = chosen.Itinerary.Legs.FirstOrDefault(l => l.IsTransit);
        if (chosenRide is null) return null;

        try
        {
            // Set out a minute after the planned walk would have started, then keep trips whose first vehicle is later.
            var earliest = chosen.FirstDeparture - chosen.WalkToStop + Duration.FromMinutes(1);
            var later = await planner.PlanDepartAfterAsync(new DepartAfterRequest(
                new GeoPoint(planned.Origin.Latitude, planned.Origin.Longitude),
                new GeoPoint(planned.Event.Place.Latitude, planned.Event.Place.Longitude),
                earliest, MaxItineraries: 5), ct);

            return later
                .Select(i => (Itinerary: i, Ride: i.Legs.FirstOrDefault(l => l.IsTransit)))
                .Where(x => x.Ride is not null && x.Ride.Start > chosenRide.Start)
                .OrderBy(x => x.Ride!.Start)
                .Select(x => x.Itinerary)
                .FirstOrDefault();
        }
        catch (JourneyPlanningException e)
        {
            logger?.LogWarning(e, "Could not look up a fallback trip for event {EventId}", planned.Event.Id);
            return null;
        }
    }
}
