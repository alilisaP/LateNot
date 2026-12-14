namespace LateNot.Planning.Domain;

public interface IJourneyPlanner
{
    /// <summary>Itineraries arriving by the deadline, best first. Throws <see cref="JourneyPlanningException"/> when the planner fails.</summary>
    Task<IReadOnlyList<Itinerary>> PlanArriveByAsync(JourneyRequest request, CancellationToken ct = default);

    /// <summary>Itineraries leaving no earlier than the given time, soonest first; they may arrive after any deadline.</summary>
    Task<IReadOnlyList<Itinerary>> PlanDepartAfterAsync(DepartAfterRequest request, CancellationToken ct = default);
}

public sealed class JourneyPlanningException(string message, Exception? inner = null) : Exception(message, inner);
