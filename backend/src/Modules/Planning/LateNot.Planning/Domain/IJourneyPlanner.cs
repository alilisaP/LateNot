namespace LateNot.Planning.Domain;

public interface IJourneyPlanner
{
    /// <summary>
    /// Itineraries arriving by <see cref="JourneyRequest.ArriveBy"/>, as returned by the planner (best first).
    /// Empty when no route exists. Throws <see cref="JourneyPlanningException"/> when the planner fails.
    /// </summary>
    Task<IReadOnlyList<Itinerary>> PlanArriveByAsync(JourneyRequest request, CancellationToken ct = default);

    /// <summary>
    /// Itineraries leaving no earlier than <see cref="DepartAfterRequest.EarliestDeparture"/>, soonest first. These may
    /// arrive after any deadline, which is what makes them useful for "what if I miss this one".
    /// Throws <see cref="JourneyPlanningException"/> when the planner fails.
    /// </summary>
    Task<IReadOnlyList<Itinerary>> PlanDepartAfterAsync(DepartAfterRequest request, CancellationToken ct = default);
}

public sealed class JourneyPlanningException(string message, Exception? inner = null) : Exception(message, inner);
