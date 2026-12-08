using LateNot.Planning.Contracts;
using LateNot.Planning.Domain;
using LateNot.Planning.Features.PlanEvent;
using LateNot.Schedule.Contracts;
using NodaTime;

namespace LateNot.Planning.Features;

/// <summary>Implements the Planning contract on top of <see cref="EventPlanner"/> (default origin only).</summary>
internal sealed class LeavePlanProvider(EventPlanner planner, IClock? clock = null) : ILeavePlanProvider
{
    public async Task<LeaveInfo?> GetLeaveInfoAsync(Guid eventId, Instant occurrenceStart, CancellationToken ct = default)
    {
        if (await PlanAsync(eventId, occurrenceStart, ct) is not { Leave: { } leave } planned) return null;

        var fallback = await planner.FindFallbackAsync(planned, ct);
        return ToInfo(planned, leave, fallback);
    }

    public async Task<IReadOnlyList<LeaveInfo>> GetOptionsAsync(Guid eventId, Instant occurrenceStart, CancellationToken ct = default)
    {
        if (await PlanAsync(eventId, occurrenceStart, ct) is not { } planned) return [];
        return planned.Options.Select(plan => ToInfo(planned, plan, fallback: null)).ToList();
    }

    public async Task<PlanStatus> GetPlanStatusAsync(Guid eventId, Instant occurrenceStart, CancellationToken ct = default) =>
        await StatusOfAsync(await PlanAsync(eventId, occurrenceStart, ct), ct);

    public async Task<PlanStatus> GetPlanStatusFromAsync(
        Guid eventId, Instant occurrenceStart, double latitude, double longitude, CancellationToken ct = default) =>
        await StatusOfAsync(await PlanAsync(eventId, occurrenceStart, ct, from: new PlaceInfo(Guid.Empty, "Your location", latitude, longitude)), ct);

    private async Task<PlanStatus> StatusOfAsync(PlanOutcome.Planned? planned, CancellationToken ct)
    {
        if (planned is null) return PlanStatus.Nothing;

        if (planned.Leave is { } leave)
            return new PlanStatus(ToInfo(planned, leave, await planner.FindFallbackAsync(planned, ct)), null);

        return new PlanStatus(null, planned.Late is { } late ? ToInfo(planned, late, fallback: null) : null);
    }

    private async Task<PlanOutcome.Planned?> PlanAsync(Guid eventId, Instant occurrenceStart, CancellationToken ct, PlaceInfo? from = null)
    {
        try
        {
            // Never offer a trip that would already have had to begin: from now on, only what can still be done counts.
            return await planner.PlanAsync(eventId, fromPlaceId: null, occurrenceStart, notBeforeFloor: clock?.GetCurrentInstant(), fromLocation: from, ct: ct) as PlanOutcome.Planned;
        }
        catch (JourneyPlanningException e)
        {
            throw new LeavePlanUnavailableException("Journey planner unavailable.", e);
        }
    }

    private static LeaveInfo ToInfo(PlanOutcome.Planned planned, LeavePlan plan, Itinerary? fallback) => new(
        planned.Event.Id, planned.Event.Title, planned.Origin.Name, planned.Event.Place.Name, planned.Event.TimeZoneId,
        plan.LeaveAt, planned.Event.StartUtc, planned.ArriveBy, plan.Itinerary.End,
        ToSteps(plan.Itinerary, planned.Event.Place.Name),
        ToFallback(fallback, planned.Event.Place.Name),
        planned.Chain is { } chain ? new LeaveChain(chain.PreviousTitle, chain.EndsAt) : null);

    private static List<LeaveStep> ToSteps(Itinerary itinerary, string destinationName)
    {
        var legs = itinerary.Legs;
        return legs.Select((leg, i) => new LeaveStep(
            leg.Mode.ToString(), leg.RouteShortName, leg.Headsign,
            leg.From.Name,
            // OTP calls the raw end coordinate "Destination"; use the user's place name for it.
            i == legs.Count - 1 && leg.To.StopId is null ? destinationName : leg.To.Name,
            leg.Start, leg.End, leg.IsTransit ? leg.Delay : Duration.Zero)).ToList();
    }

    private static LeaveFallback? ToFallback(Itinerary? itinerary, string destinationName)
    {
        var ride = itinerary?.Legs.FirstOrDefault(l => l.IsTransit);
        if (itinerary is null || ride is null) return null;

        var step = new LeaveStep(ride.Mode.ToString(), ride.RouteShortName, ride.Headsign, ride.From.Name, ride.To.Name, ride.Start, ride.End, ride.Delay);
        return new LeaveFallback(step, itinerary.End);
    }
}
