using NodaTime;

namespace LateNot.Schedule.Contracts;

/// <summary>Read-only view of the current user's schedule, for other modules. Everything is scoped to the current user.</summary>
public interface IScheduleReader
{
    /// <summary>The event with its place, or null if it doesn't exist (or belongs to someone else).</summary>
    Task<EventForPlanning?> GetEventAsync(Guid eventId, CancellationToken ct = default);

    /// <summary>Events starting in [from, to), earliest first, each with its place.</summary>
    Task<IReadOnlyList<EventForPlanning>> GetEventsStartingBetweenAsync(Instant from, Instant to, CancellationToken ct = default);

    /// <summary>The place, or null if it doesn't exist (or belongs to someone else).</summary>
    Task<PlaceInfo?> GetPlaceAsync(Guid placeId, CancellationToken ct = default);

    /// <summary>The user's settings, or the defaults when none are saved yet.</summary>
    Task<PlanningSettings> GetSettingsAsync(CancellationToken ct = default);
}

public sealed record PlaceInfo(Guid Id, string Name, double Latitude, double Longitude);

/// <param name="TimeZoneId">IANA zone the event was entered in; use it to present times to the user.</param>
public sealed record EventForPlanning(
    Guid Id, string Title, Instant StartUtc, string TimeZoneId, int ArriveEarlyMinutes, PlaceInfo Place);

public sealed record PlanningSettings(Guid? DefaultOriginPlaceId, int BufferMinutes);
