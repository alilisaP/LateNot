using LateNot.Schedule.Contracts;
using LateNot.Schedule.Domain;
using Microsoft.EntityFrameworkCore;
using NodaTime;

namespace LateNot.Schedule.Infrastructure;

internal sealed class ScheduleReader(ScheduleDbContext db) : IScheduleReader
{
    public async Task<EventForPlanning?> GetEventAsync(Guid eventId, CancellationToken ct = default)
    {
        var evt = await db.Events.AsNoTracking().Include(e => e.Place).SingleOrDefaultAsync(e => e.Id == eventId, ct);
        return evt is null ? null : new EventForPlanning(evt.Id, evt.Title, evt.StartUtc, evt.TimeZoneId, evt.ArriveEarlyMinutes, ToInfo(evt.Place));
    }

    public async Task<IReadOnlyList<EventForPlanning>> GetEventsStartingBetweenAsync(
        Instant from, Instant to, CancellationToken ct = default)
    {
        var events = await db.Events.AsNoTracking().Include(e => e.Place)
            .Where(e => e.StartUtc >= from && e.StartUtc < to)
            .OrderBy(e => e.StartUtc)
            .ToListAsync(ct);
        return events
            .Select(e => new EventForPlanning(e.Id, e.Title, e.StartUtc, e.TimeZoneId, e.ArriveEarlyMinutes, ToInfo(e.Place)))
            .ToList();
    }

    public async Task<PlaceInfo?> GetPlaceAsync(Guid placeId, CancellationToken ct = default)
    {
        var place = await db.Places.AsNoTracking().SingleOrDefaultAsync(p => p.Id == placeId, ct);
        return place is null ? null : ToInfo(place);
    }

    public async Task<PlanningSettings> GetSettingsAsync(CancellationToken ct = default)
    {
        var settings = await db.UserSettings.AsNoTracking().SingleOrDefaultAsync(ct);
        return settings is null
            ? new PlanningSettings(null, UserSettings.DefaultBufferMinutes)
            : new PlanningSettings(settings.DefaultOriginPlaceId, settings.BufferMinutes);
    }

    private static PlaceInfo ToInfo(Place p) => new(p.Id, p.Name, p.Location.Y, p.Location.X);
}
