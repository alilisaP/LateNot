namespace LateNot.Planning.Domain;

public interface IJourneyPlanner
{
    /// <summary>
    /// Itineraries arriving by <see cref="JourneyRequest.ArriveBy"/>, as returned by the planner (best first).
    /// Empty when no route exists. Throws <see cref="JourneyPlanningException"/> when the planner fails.
    /// </summary>
    Task<IReadOnlyList<Itinerary>> PlanArriveByAsync(JourneyRequest request, CancellationToken ct = default);
}

public sealed class JourneyPlanningException(string message, Exception? inner = null) : Exception(message, inner);
