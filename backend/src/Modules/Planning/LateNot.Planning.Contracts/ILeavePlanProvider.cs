using NodaTime;

namespace LateNot.Planning.Contracts;

/// <summary>When the current user must leave for an event, as other modules (reminders) need to know it.</summary>
public interface ILeavePlanProvider
{
    /// <summary>
    /// Plans one occurrence of the event (identified by its start, as given by <c>IScheduleReader</c>) from the user's
    /// default origin. Returns null when there is nothing to tell:
    /// no origin is set, the event is unknown, or no journey arrives in time.
    /// Throws <see cref="LeavePlanUnavailableException"/> when planning failed temporarily (e.g. OpenTripPlanner is down).
    /// </summary>
    Task<LeaveInfo?> GetLeaveInfoAsync(Guid eventId, Instant occurrenceStart, CancellationToken ct = default);

    /// <summary>
    /// Every journey that gets the user there in time, recommended one first (same ranking as <see cref="GetLeaveInfoAsync"/>).
    /// Empty when there is nothing to tell. Throws <see cref="LeavePlanUnavailableException"/> on a temporary failure.
    /// </summary>
    Task<IReadOnlyList<LeaveInfo>> GetOptionsAsync(Guid eventId, Instant occurrenceStart, CancellationToken ct = default);

    /// <summary>
    /// The plan as it looks right now, live delays included, and never one that would have had to start in the past.
    /// Unlike <see cref="GetLeaveInfoAsync"/> it also says when delays made every journey late (<see cref="PlanStatus.Late"/>),
    /// which is what re-planning needs to tell the user. Throws <see cref="LeavePlanUnavailableException"/> on a temporary failure.
    /// </summary>
    Task<PlanStatus> GetPlanStatusAsync(Guid eventId, Instant occurrenceStart, CancellationToken ct = default);

    /// <summary>
    /// The same plan, but starting from a point (latitude/longitude, e.g. where the user is standing after sharing their location)
    /// instead of the default origin or a previous event. Nothing can start before now. The point is only used to plan; it is not kept.
    /// Throws <see cref="LeavePlanUnavailableException"/> on a temporary failure.
    /// </summary>
    Task<PlanStatus> GetPlanStatusFromAsync(
        Guid eventId, Instant occurrenceStart, double latitude, double longitude, CancellationToken ct = default);
}

/// <param name="OnTime">The recommended journey that arrives in time; null when there is none (or nothing to plan from).</param>
/// <param name="Late">Set only when <paramref name="OnTime"/> is null because delays made every journey late: the soonest one. Its <c>ArrivesAt</c> is after <c>ArriveBy</c>.</param>
public sealed record PlanStatus(LeaveInfo? OnTime, LeaveInfo? Late)
{
    public static readonly PlanStatus Nothing = new(null, null);
}

/// <param name="TimeZoneId">IANA zone of the event, for showing times to the user.</param>
/// <param name="EventStart">When the event itself starts (ArriveBy is earlier when the event has an arrive-early margin).</param>
/// <param name="Steps">The whole journey in order: walks and rides, including transfers.</param>
/// <param name="Chain">Set when the journey starts at the previous event's place instead of the default origin.</param>
/// <param name="Fallback">What to take if the first vehicle is missed; null when unknown or not applicable (walk-only trips).</param>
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

/// <summary>The event the user is coming from, when journeys are chained, and when it ends.</summary>
public sealed record LeaveChain(string PreviousTitle, Instant EndsAt);

/// <summary>The next trip after the planned one: its first ride and when it gets you there (possibly after the deadline).</summary>
public sealed record LeaveFallback(LeaveStep FirstRide, Instant ArrivesAt);

/// <summary>One leg of the journey. For a ride, <see cref="From"/> is the boarding stop and <see cref="To"/> where to get off.</summary>
/// <param name="Mode">Walk, Tram, Bus, Subway, Rail or Other.</param>
/// <param name="Line">Route number such as "33" or "M1"; null for walks.</param>
/// <param name="Headsign">The vehicle's direction (its terminus), shown on the vehicle and stop display; null for walks.</param>
/// <param name="Delay">How late the vehicle is expected to be compared with the timetable (already included in Start and End); zero when on time or unknown.</param>
public sealed record LeaveStep(
    string Mode, string? Line, string? Headsign, string From, string To, Instant Start, Instant End, Duration Delay = default)
{
    public bool IsWalk => Mode == "Walk";
}

public sealed class LeavePlanUnavailableException(string message, Exception? inner = null) : Exception(message, inner);
