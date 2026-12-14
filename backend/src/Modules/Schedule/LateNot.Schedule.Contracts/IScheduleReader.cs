using NodaTime;

namespace LateNot.Schedule.Contracts;

/// <summary>Read-only view of the current user's schedule for other modules.</summary>
public interface IScheduleReader
{
    /// <summary>
    /// One occurrence with its place. Without occurrenceStart: a one-off's only occurrence, or a series' next one that has not ended.
    /// Null when the event, the occurrence or the series is gone.
    /// </summary>
    Task<EventForPlanning?> GetEventAsync(Guid eventId, Instant? occurrenceStart = null, CancellationToken ct = default);

    /// <summary>Occurrences starting in [from, to), earliest first.</summary>
    Task<IReadOnlyList<EventForPlanning>> GetEventsStartingBetweenAsync(Instant from, Instant to, CancellationToken ct = default);

    /// <summary>The occurrence that ended latest, no more than "within" before start; used to chain journeys.</summary>
    Task<PrecedingEvent?> GetPrecedingEventAsync(Instant start, Duration within, CancellationToken ct = default);

    Task<PlaceInfo?> GetPlaceAsync(Guid placeId, CancellationToken ct = default);

    Task<PlanningSettings> GetSettingsAsync(CancellationToken ct = default);
}

public sealed record PlaceInfo(Guid Id, string Name, double Latitude, double Longitude);

/// <summary>One occurrence of an event, identified by (Id, StartUtc).</summary>
/// <param name="EndUtc">Null when not known.</param>
public sealed record EventForPlanning(
    Guid Id, string Title, Instant StartUtc, string TimeZoneId, int ArriveEarlyMinutes, PlaceInfo Place, Instant? EndUtc = null);

public sealed record PrecedingEvent(Guid Id, string Title, Instant StartUtc, Instant EndUtc, PlaceInfo Place);

public sealed record PlanningSettings(Guid? DefaultOriginPlaceId, int BufferMinutes);
