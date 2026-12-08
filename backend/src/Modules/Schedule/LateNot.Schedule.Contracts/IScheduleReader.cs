using NodaTime;

namespace LateNot.Schedule.Contracts;

/// <summary>Read-only view of the current user's schedule, for other modules. Everything is scoped to the current user.</summary>
public interface IScheduleReader
{
    /// <summary>
    /// One occurrence of the event, with its place. <paramref name="occurrenceStart"/> picks the occurrence (it must be
    /// exactly one of the event's start times); omitted, a one-off event gives its only occurrence and a recurring one
    /// gives the next occurrence that has not ended yet. Null if the event doesn't exist (or belongs to someone else),
    /// the given start is not an occurrence, or the series is over.
    /// </summary>
    Task<EventForPlanning?> GetEventAsync(Guid eventId, Instant? occurrenceStart = null, CancellationToken ct = default);

    /// <summary>Occurrences starting in [from, to), earliest first, each with its place. A recurring event contributes one per occurrence.</summary>
    Task<IReadOnlyList<EventForPlanning>> GetEventsStartingBetweenAsync(Instant from, Instant to, CancellationToken ct = default);

    /// <summary>
    /// The occurrence the user attends just before <paramref name="start"/>: the one that ends latest at or before it,
    /// provided it ended no more than <paramref name="within"/> earlier. Null when there is none. Used to chain journeys.
    /// </summary>
    Task<PrecedingEvent?> GetPrecedingEventAsync(Instant start, Duration within, CancellationToken ct = default);

    /// <summary>The place, or null if it doesn't exist (or belongs to someone else).</summary>
    Task<PlaceInfo?> GetPlaceAsync(Guid placeId, CancellationToken ct = default);

    /// <summary>The user's settings, or the defaults when none are saved yet.</summary>
    Task<PlanningSettings> GetSettingsAsync(CancellationToken ct = default);
}

public sealed record PlaceInfo(Guid Id, string Name, double Latitude, double Longitude);

/// <summary>One occurrence of an event. <c>(Id, StartUtc)</c> identifies it; a one-off event has exactly one.</summary>
/// <param name="StartUtc">When this occurrence starts (not the series' first start).</param>
/// <param name="TimeZoneId">IANA zone the event was entered in; use it to present times to the user.</param>
/// <param name="EndUtc">When this occurrence ends; null when not known (the planner does not need it, a day view does).</param>
public sealed record EventForPlanning(
    Guid Id, string Title, Instant StartUtc, string TimeZoneId, int ArriveEarlyMinutes, PlaceInfo Place, Instant? EndUtc = null);

/// <summary>An occurrence that finished before another one starts.</summary>
public sealed record PrecedingEvent(Guid Id, string Title, Instant StartUtc, Instant EndUtc, PlaceInfo Place);

public sealed record PlanningSettings(Guid? DefaultOriginPlaceId, int BufferMinutes);
