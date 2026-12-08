using LateNot.Schedule.Contracts;
using LateNot.Schedule.Domain;
using Microsoft.EntityFrameworkCore;
using NodaTime;

namespace LateNot.Schedule.Infrastructure;

internal sealed class ScheduleReader(ScheduleDbContext db, IClock clock) : IScheduleReader
{
    /// <summary>How far ahead to look for the "next" occurrence of a recurring event.</summary>
    private static readonly Duration NextOccurrenceSearch = Duration.FromDays(400);

    public async Task<EventForPlanning?> GetEventAsync(Guid eventId, Instant? occurrenceStart = null, CancellationToken ct = default)
    {
        var evt = await db.Events.AsNoTracking().Include(e => e.Place).SingleOrDefaultAsync(e => e.Id == eventId, ct);
        if (evt is null) return null;

        Occurrence? occurrence;
        if (occurrenceStart is { } at)
            occurrence = evt.OccurrencesBetween(at, at + Duration.Epsilon).Cast<Occurrence?>().FirstOrDefault();
        else if (!evt.IsRecurring)
            occurrence = new Occurrence(evt.StartUtc, evt.EndUtc);
        else
        {
            var now = clock.GetCurrentInstant();
            var length = evt.EndUtc - evt.StartUtc;
            occurrence = evt.OccurrencesBetween(now - length, now + NextOccurrenceSearch)
                .Where(o => o.End > now).Cast<Occurrence?>().FirstOrDefault();
        }

        return occurrence is null ? null : ToPlanning(evt, occurrence);
    }

    public async Task<IReadOnlyList<EventForPlanning>> GetEventsStartingBetweenAsync(
        Instant from, Instant to, CancellationToken ct = default)
    {
        // A series can have occurrences in the window whenever it began before the window ends.
        var events = await db.Events.AsNoTracking().Include(e => e.Place)
            .Where(e => e.StartUtc < to && (e.RecurrenceRule != null || e.StartUtc >= from))
            .ToListAsync(ct);
        return events
            .SelectMany(e => e.OccurrencesBetween(from, to).Select(o => ToPlanning(e, o)))
            .OrderBy(e => e.StartUtc).ThenBy(e => e.Title)
            .ToList();
    }

    public async Task<PrecedingEvent?> GetPrecedingEventAsync(Instant start, Duration within, CancellationToken ct = default)
    {
        var earliestEnd = start - within;
        var events = await db.Events.AsNoTracking().Include(e => e.Place)
            .Where(e => e.StartUtc < start && (e.RecurrenceRule != null || e.EndUtc >= earliestEnd))
            .ToListAsync(ct);

        return events
            .SelectMany(e =>
            {
                var length = e.EndUtc - e.StartUtc;
                return e.OccurrencesBetween(earliestEnd - length, start)
                    .Where(o => o.End <= start && o.End >= earliestEnd)
                    .Select(o => new PrecedingEvent(e.Id, e.Title, o.Start, o.End, ToInfo(e.Place)));
            })
            .OrderByDescending(p => p.EndUtc).ThenByDescending(p => p.StartUtc)
            .FirstOrDefault();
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

    private static EventForPlanning ToPlanning(Event e, Occurrence o) =>
        new(e.Id, e.Title, o.Start, e.TimeZoneId, e.ArriveEarlyMinutes, ToInfo(e.Place), o.End);

    private static PlaceInfo ToInfo(Place p) => new(p.Id, p.Name, p.Location.Y, p.Location.X);
}
