using LateNot.Live.Contracts;
using LateNot.Planning.Domain;
using LateNot.Schedule.Contracts;
using Microsoft.Extensions.Logging;
using NodaTime;

namespace LateNot.Planning.Features.PlanEvent;

internal abstract record PlanOutcome
{
    public sealed record EventNotFound : PlanOutcome;

    public sealed record OriginNotFound : PlanOutcome;

    public sealed record NoOrigin : PlanOutcome;

    /// <param name="Late">Set when delays made every journey late: the soonest one.</param>
    public sealed record Planned(
        EventForPlanning Event, PlaceInfo Origin, Instant ArriveBy, IReadOnlyList<LeavePlan> Options, ChainLink? Chain = null, LeavePlan? Late = null)
        : PlanOutcome
    {
        public LeavePlan? Leave => Options.Count == 0 ? null : Options[0];
    }
}

/// <summary>The previous event a journey chains from; StayPut means it is at the same place.</summary>
internal sealed record ChainLink(string PreviousTitle, Instant EndsAt, bool StayPut);

/// <summary>Resolves the origin, plans arrive-by and picks the best itinerary.</summary>
internal sealed class EventPlanner(
    IScheduleReader schedule, IJourneyPlanner planner, ILogger<EventPlanner>? logger = null, ILiveDelays? liveDelays = null)
{
    /// <summary>An event ending this long before the next one counts as back to back: travel from it, not from home.</summary>
    public static readonly Duration ChainWindow = Duration.FromMinutes(60);

    /// <summary>Journeys requested from the planner; many, because the same line at several times collapses into one route.</summary>
    private const int PlannedItineraries = 20;

    public async Task<PlanOutcome> PlanAsync(
        Guid eventId, Guid? fromPlaceId, Instant? occurrenceStart = null, Instant? notBeforeFloor = null,
        PlaceInfo? fromLocation = null, CancellationToken ct = default)
    {
        var evt = await schedule.GetEventAsync(eventId, occurrenceStart, ct);
        if (evt is null) return new PlanOutcome.EventNotFound();

        var settings = await schedule.GetSettingsAsync(ct);

        // Origin priority: explicit, then the previous event's place, then the default origin.
        PlaceInfo origin;
        ChainLink? chain = null;
        Instant? notBefore = null;
        var preceding = fromPlaceId is null && fromLocation is null
            ? await schedule.GetPrecedingEventAsync(evt.StartUtc, ChainWindow, ct)
            : null;

        if (fromLocation is not null)
        {
            origin = fromLocation;
        }
        else if (preceding is not null)
        {
            origin = preceding.Place;
            notBefore = preceding.EndUtc;
            chain = new ChainLink(preceding.Title, preceding.EndUtc, StayPut: preceding.Place.Id == evt.Place.Id);
        }
        else
        {
            var originId = fromPlaceId ?? settings.DefaultOriginPlaceId;
            if (originId is null) return new PlanOutcome.NoOrigin();

            var found = await schedule.GetPlaceAsync(originId.Value, ct);
            if (found is null)
                return fromPlaceId is not null ? new PlanOutcome.OriginNotFound() : new PlanOutcome.NoOrigin();
            origin = found;
        }

        if (notBeforeFloor is { } floor && (notBefore is null || floor > notBefore)) notBefore = floor;

        var arriveBy = evt.StartUtc - Duration.FromMinutes(evt.ArriveEarlyMinutes);
        if (chain is { StayPut: true })
            return new PlanOutcome.Planned(evt, origin, arriveBy, [], chain);

        var itineraries = await planner.PlanArriveByAsync(new JourneyRequest(
            new GeoPoint(origin.Latitude, origin.Longitude),
            new GeoPoint(evt.Place.Latitude, evt.Place.Longitude),
            arriveBy, MaxItineraries: PlannedItineraries), ct);

        // The timetable says what should happen; live data says what is happening.
        var live = liveDelays is null ? itineraries : LiveAdjuster.Apply(itineraries, liveDelays);

        var buffer = Duration.FromMinutes(settings.BufferMinutes);
        var options = LeaveTimeCalculator.Rank(live, buffer, arriveBy, notBefore: notBefore);
        var late = options.Count == 0 && live.Count > 0
            ? LeaveTimeCalculator.EarliestArrival(live, buffer, arriveBy, notBefore)
            : null;
        return new PlanOutcome.Planned(evt, origin, arriveBy, options, chain, late);
    }

    /// <summary>The next trip whose first vehicle leaves later; best effort, null when unavailable.</summary>
    public async Task<Itinerary?> FindFallbackAsync(PlanOutcome.Planned planned, CancellationToken ct = default)
    {
        if (planned.Leave is not { } chosen) return null;
        var chosenRide = chosen.Itinerary.Legs.FirstOrDefault(l => l.IsTransit);
        if (chosenRide is null) return null;

        try
        {
            // Start a minute after the planned walk, then keep trips whose first vehicle is later.
            var earliest = chosen.FirstDeparture - chosen.WalkToStop + Duration.FromMinutes(1);
            var later = await planner.PlanDepartAfterAsync(new DepartAfterRequest(
                new GeoPoint(planned.Origin.Latitude, planned.Origin.Longitude),
                new GeoPoint(planned.Event.Place.Latitude, planned.Event.Place.Longitude),
                earliest, MaxItineraries: 5), ct);

            IReadOnlyList<Itinerary> adjusted = liveDelays is null ? later : LiveAdjuster.Apply(later, liveDelays);
            return adjusted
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
