using NodaTime;

namespace LateNot.Planning.Contracts;

/// <summary>When the user must leave for an event.</summary>
public interface ILeavePlanProvider
{
    /// <summary>Plans one occurrence from the default origin. Null when there is nothing to tell; throws <see cref="LeavePlanUnavailableException"/> on a temporary failure.</summary>
    Task<LeaveInfo?> GetLeaveInfoAsync(Guid eventId, Instant occurrenceStart, CancellationToken ct = default);

    /// <summary>Every journey that arrives in time, recommended first.</summary>
    Task<IReadOnlyList<LeaveInfo>> GetOptionsAsync(Guid eventId, Instant occurrenceStart, CancellationToken ct = default);

    /// <summary>The plan with live delays; also reports when delays made every journey late.</summary>
    Task<PlanStatus> GetPlanStatusAsync(Guid eventId, Instant occurrenceStart, CancellationToken ct = default);

    /// <summary>The same plan from a point (used only to plan, never stored) instead of the default origin.</summary>
    Task<PlanStatus> GetPlanStatusFromAsync(
        Guid eventId, Instant occurrenceStart, double latitude, double longitude, CancellationToken ct = default);
}

/// <param name="Late">The soonest journey, set only when delays made every journey late.</param>
public sealed record PlanStatus(LeaveInfo? OnTime, LeaveInfo? Late)
{
    public static readonly PlanStatus Nothing = new(null, null);
}

/// <param name="EventStart">ArriveBy is earlier than this when the event has an arrive-early margin.</param>
/// <param name="Fallback">The next trip if the first vehicle is missed; null for walk-only trips.</param>
public sealed record LeaveInfo(
    Guid EventId,
    string EventTitle,
    string OriginName,
    string DestinationName,
    string TimeZoneId,
    Instant LeaveAt,
    Instant EventStart,
    Instant ArriveBy,
    Instant ArrivesAt,
    IReadOnlyList<LeaveStep> Steps,
    LeaveFallback? Fallback = null,
    LeaveChain? Chain = null);

/// <summary>The event the user comes from when journeys are chained.</summary>
public sealed record LeaveChain(string PreviousTitle, Instant EndsAt);

/// <summary>The next trip after the planned one; it may arrive after the deadline.</summary>
public sealed record LeaveFallback(LeaveStep FirstRide, Instant ArrivesAt);

/// <summary>One leg of the journey; for a ride, From is the boarding stop.</summary>
/// <param name="Delay">Expected lateness, already included in Start and End.</param>
public sealed record LeaveStep(
    string Mode, string? Line, string? Headsign, string From, string To, Instant Start, Instant End, Duration Delay = default)
{
    public bool IsWalk => Mode == "Walk";
}

public sealed class LeavePlanUnavailableException(string message, Exception? inner = null) : Exception(message, inner);
