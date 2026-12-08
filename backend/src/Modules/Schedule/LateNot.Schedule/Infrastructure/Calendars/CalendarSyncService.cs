using LateNot.Schedule.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using NodaTime;

namespace LateNot.Schedule.Infrastructure.Calendars;

/// <param name="Created">New events stored.</param>
/// <param name="Unresolved">Locations that could not be placed on the map; their events were not imported.</param>
/// <param name="Pending">Locations not looked up yet in this run; a later sync continues.</param>
public sealed record SyncReport(
    int Created, int Updated, int Removed, int SkippedNoLocation, int SkippedPast, int AllDaySkipped, int CancelledSkipped,
    IReadOnlyList<string> Unresolved, int Pending);

public sealed class CalendarSyncOptions
{
    public const string SectionName = "CalendarSync";

    public bool Enabled { get; set; } = true;
    public int IntervalMinutes { get; set; } = 30;

    /// <summary>Geocoding takes about a second a lookup, so a run does only this many new ones and carries on next time.</summary>
    public int MaxNewLookupsPerRun { get; set; } = 20;
}

/// <summary>
/// Makes the user's events match a calendar feed: events with a usable location are created or updated, events that
/// left the feed (or lost their location) are removed. Past events are not imported, but ones already imported stay.
/// A failed fetch or an unreadable feed changes nothing, so a broken link never wipes the schedule.
/// </summary>
internal sealed class CalendarSyncService(
    ScheduleDbContext db, ICalendarFetcher fetcher, LocationResolver resolver, IClock clock,
    Microsoft.Extensions.Options.IOptions<CalendarSyncOptions> options, ILogger<CalendarSyncService> logger)
{
    /// <summary>Events that ended within this long ago are still imported (they may be the "previous event" of a chain).</summary>
    private static readonly Duration PastGrace = Duration.FromDays(1);

    private static readonly Duration SeriesLookahead = Duration.FromDays(366 * 2);

    public async Task<SyncReport> SyncAsync(CalendarSource source, CancellationToken ct = default)
    {
        var now = clock.GetCurrentInstant();
        ParsedCalendar parsed;
        try
        {
            var text = await fetcher.FetchAsync(new Uri(source.Url), ct);
            parsed = IcsParser.Parse(text, source.TimeZoneId);
        }
        catch (Exception e) when (e is CalendarFetchException or InvalidCalendarException)
        {
            source.RecordFailure(now, e.Message);
            await db.SaveChangesAsync(ct);
            logger.LogWarning("Syncing calendar {CalendarId} failed: {Reason}", source.Id, e.Message);
            throw;
        }

        var existing = await db.Events.Where(e => e.SourceId == source.Id).ToDictionaryAsync(e => e.ExternalId!, ct);
        var session = resolver.Start(options.Value.MaxNewLookupsPerRun);
        var cutoff = now - PastGrace;

        var seen = new HashSet<string>();
        var unresolved = new List<string>();
        int created = 0, updated = 0, noLocation = 0, past = 0, pending = 0;

        foreach (var entry in parsed.Entries.OrderBy(e => e.Start))
        {
            if (entry.Location is null) { noLocation++; continue; }
            seen.Add(entry.ExternalId);   // present in the feed: never removed because of a failed lookup below

            if (IsOver(entry, cutoff)) { past++; continue; }

            var result = await session.ResolveAsync(entry.Location, ct);
            switch (result)
            {
                case LocationResult.Deferred:
                    pending++;
                    continue;
                case LocationResult.Unresolved:
                    if (!unresolved.Contains(entry.Location)) unresolved.Add(entry.Location);
                    continue;
                case LocationResult.Found found:
                    if (existing.TryGetValue(entry.ExternalId, out var current))
                    {
                        if (current.UpdateFromImport(entry.Title, found.Place.Id, entry.Start, entry.End, entry.TimeZoneId,
                                entry.RecurrenceRule, entry.ExcludedStarts))
                            updated++;
                    }
                    else
                    {
                        db.Events.Add(Event.Import(source.Id, entry.ExternalId, entry.Title, found.Place.Id, entry.Start, entry.End,
                            entry.TimeZoneId, entry.RecurrenceRule, entry.ExcludedStarts));
                        created++;
                    }
                    break;
            }
        }

        var gone = existing.Where(kv => !seen.Contains(kv.Key)).Select(kv => kv.Value).ToList();
        db.Events.RemoveRange(gone);

        // Count a location once however many events share it.
        source.RecordSuccess(now, unresolved, pending);
        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "Synced calendar {CalendarId}: {Created} created, {Updated} updated, {Removed} removed, {Unresolved} unresolved, {Pending} pending",
            source.Id, created, updated, gone.Count, unresolved.Count, pending);

        return new SyncReport(created, updated, gone.Count, noLocation, past, parsed.AllDaySkipped, parsed.CancelledSkipped, unresolved, pending);
    }

    /// <summary>A one-off that ended before the cutoff, or a series with no occurrence left from it on.</summary>
    private static bool IsOver(CalendarEntry entry, Instant cutoff)
    {
        if (entry.RecurrenceRule is null) return entry.End < cutoff;
        return OccurrenceExpander.Expand(entry.Start, entry.End, entry.TimeZoneId, entry.RecurrenceRule,
            cutoff, cutoff + SeriesLookahead, entry.ExcludedStarts).Count == 0;
    }
}
