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

    /// <summary>No explicit origin was given and the user has no default origin.</summary>
    public sealed record NoOrigin : PlanOutcome;

    /// <param name="Chain">Set when the journey starts where the previous event was instead of the default origin.</param>
    /// <param name="Options">Every itinerary that arrives in time, recommended first. Empty when none does.</param>
    /// <param name="Late">
    /// Only when <paramref name="Options"/> is empty although the timetable has journeys (live delays made them all late):
    /// the one that gets there soonest, so the user can be told how late they will be.
    /// </param>
    public sealed record Planned(
        EventForPlanning Event, PlaceInfo Origin, Instant ArriveBy, IReadOnlyList<LeavePlan> Options, ChainLink? Chain = null, LeavePlan? Late = null)
        : PlanOutcome
    {
        /// <summary>The recommended plan; null when no itinerary arrives in time.</summary>
        public LeavePlan? Leave => Options.Count == 0 ? null : Options[0];
    }
}

/// <summary>The previous event a journey is chained from. <paramref name="StayPut"/>: it was at the same place, so there is nowhere to travel.</summary>
internal sealed record ChainLink(string PreviousTitle, Instant EndsAt, bool StayPut);

/// <summary>Works out when to leave for an event: resolves the origin, plans arrive-by, picks the best itinerary.</summary>
internal sealed class EventPlanner(
    IScheduleReader schedule, IJourneyPlanner planner, ILogger<EventPlanner>? logger = null, ILiveDelays? liveDelays = null)
{
    /// <summary>
    /// An event that ends no more than this long before the next one starts counts as "back to back": the user goes
    /// straight from one to the other instead of from home.
    /// </summary>
    public static readonly Duration ChainWindow = Duration.FromMinutes(60);

    /// <summary>
    /// How many journeys to ask the planner for. It returns the best by its own cost, so a few more than the ones shown first
    /// keep a fast journey with a transfer from being squeezed out by direct but slower ones. The same line at several times counts as one route, so many results are needed to leave a handful of different routes.
    /// </summary>
    private const int PlannedItineraries = 20;

    /// <param name="occurrenceStart">Which occurrence of a recurring event; omitted, the next one (or the only one).</param>
    /// <param name="notBeforeFloor">
    /// The earliest the user can set off, typically "now" when re-planning: a trip whose walk would have had to begin earlier is
    /// no option any more. Combined with the end of a chained previous event, the later of the two counts.
    /// </param>
    /// <param name="fromLocation">
    /// Start from this point (e.g. where the user is right now) instead of a saved place. It wins over everything else:
    /// the default origin, and also chaining from a previous event.
    /// </param>
    public async Task<PlanOutcome> PlanAsync(
        Guid eventId, Guid? fromPlaceId, Instant? occurrenceStart = null, Instant? notBeforeFloor = null,
        PlaceInfo? fromLocation = null, CancellationToken ct = default)
    {
        var evt = await schedule.GetEventAsync(eventId, occurrenceStart, ct);
        if (evt is null) return new PlanOutcome.EventNotFound();

        var settings = await schedule.GetSettingsAsync(ct);

        // Explicit origin wins. Otherwise, coming straight from another event means starting where that was,
        // and failing that the user's default origin.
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

        // The timetable says what should happen; the live data says what is happening (a late tram makes the timetable's trip late).
        var live = liveDelays is null ? itineraries : LiveAdjuster.Apply(itineraries, liveDelays);

        var buffer = Duration.FromMinutes(settings.BufferMinutes);
        var options = LeaveTimeCalculator.Rank(live, buffer, arriveBy, notBefore: notBefore);
        var late = options.Count == 0 && live.Count > 0
            ? LeaveTimeCalculator.EarliestArrival(live, buffer, arriveBy, notBefore)
            : null;
        return new PlanOutcome.Planned(evt, origin, arriveBy, options, chain, late);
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
