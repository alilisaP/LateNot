using LateNot.Schedule.Domain;
using LateNot.Schedule.Infrastructure;
using LateNot.Schedule.Infrastructure.Calendars;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using NodaTime;

namespace LateNot.Schedule.Features.Calendars;

public sealed record LinkCalendarRequest(string Name, string Url, string? TimeZoneId = null);

/// <param name="Source">Only the website the calendar lives on: the full address is a secret and is never returned.</param>
/// <param name="EventCount">Events currently imported from this calendar.</param>
/// <param name="UnresolvedLocations">Locations that could not be found on the map. Their events are not imported; rename the location in the calendar, or add a place with that exact name.</param>
/// <param name="Report">What the sync that was just run did; absent when listing.</param>
public sealed record CalendarResponse(
    Guid Id,
    string Name,
    string Source,
    string TimeZoneId,
    DateTimeOffset? LastSyncedAt,
    string? LastError,
    int EventCount,
    IReadOnlyList<string> UnresolvedLocations,
    int PendingLocations,
    SyncReport? Report = null);

internal static class CalendarEndpoints
{
    public const string DefaultTimeZone = "Europe/Warsaw";

    public static void Map(IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/calendars");
        group.MapPost("/", Link);
        group.MapGet("/", List);
        group.MapPost("/{id:guid}/sync", Sync);
        group.MapDelete("/{id:guid}", Unlink);
    }

    private static async Task<IResult> Link(
        LinkCalendarRequest request, ScheduleDbContext db, CalendarSyncService sync, CancellationToken ct)
    {
        var errors = new Dictionary<string, string[]>();
        if (string.IsNullOrWhiteSpace(request.Name) || request.Name.Length > 200)
            errors["name"] = ["A name of up to 200 characters is required."];
        if (!CalendarUrl.TryNormalize(request.Url, out var uri, out var urlError))
            errors["url"] = [urlError];
        var zone = request.TimeZoneId ?? DefaultTimeZone;
        if (DateTimeZoneProviders.Tzdb.GetZoneOrNull(zone) is null)
            errors["timeZoneId"] = ["Unknown time zone. Use an IANA id such as 'Europe/Warsaw'."];
        if (errors.Count > 0) return Results.ValidationProblem(errors);

        var source = new CalendarSource(request.Name, uri, zone);
        db.CalendarSources.Add(source);
        await db.SaveChangesAsync(ct);

        SyncReport report;
        try
        {
            report = await sync.SyncAsync(source, ct);
        }
        catch (Exception e) when (e is CalendarFetchException or InvalidCalendarException)
        {
            // Do not keep a link that does not work.
            db.CalendarSources.Remove(source);
            await db.SaveChangesAsync(ct);
            return Results.Problem(title: "The calendar could not be read.", detail: e.Message, statusCode: StatusCodes.Status422UnprocessableEntity);
        }

        return Results.Json(await ToResponse(db, source, report, ct), statusCode: StatusCodes.Status201Created);
    }

    private static async Task<IResult> List(ScheduleDbContext db, CancellationToken ct)
    {
        var sources = await db.CalendarSources.AsNoTracking().OrderBy(s => s.Name).ToListAsync(ct);
        var counts = await db.Events.AsNoTracking().Where(e => e.SourceId != null)
            .GroupBy(e => e.SourceId!.Value).Select(g => new { Id = g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Id, g => g.Count, ct);
        return Results.Ok(sources.Select(s => ToResponse(s, counts.GetValueOrDefault(s.Id), report: null)));
    }

    private static async Task<IResult> Sync(Guid id, ScheduleDbContext db, CalendarSyncService sync, CancellationToken ct)
    {
        var source = await db.CalendarSources.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (source is null) return Results.Problem(title: "Calendar not found.", statusCode: StatusCodes.Status404NotFound);

        try
        {
            var report = await sync.SyncAsync(source, ct);
            return Results.Ok(await ToResponse(db, source, report, ct));
        }
        catch (CalendarFetchException e)
        {
            return Results.Problem(title: "The calendar could not be fetched.", detail: e.Message, statusCode: StatusCodes.Status502BadGateway);
        }
        catch (InvalidCalendarException e)
        {
            return Results.Problem(title: "The calendar could not be read.", detail: e.Message, statusCode: StatusCodes.Status422UnprocessableEntity);
        }
    }

    /// <summary>Unlinks a calendar. Its imported events are deleted unless <paramref name="keepEvents"/> is true.</summary>
    private static async Task<IResult> Unlink(Guid id, bool? keepEvents, ScheduleDbContext db, CancellationToken ct)
    {
        var source = await db.CalendarSources.FirstOrDefaultAsync(s => s.Id == id, ct);
        if (source is null) return Results.Problem(title: "Calendar not found.", statusCode: StatusCodes.Status404NotFound);

        var events = await db.Events.Where(e => e.SourceId == id).ToListAsync(ct);
        if (keepEvents == true) events.ForEach(e => e.DetachFromSource());
        else db.Events.RemoveRange(events);

        db.CalendarSources.Remove(source);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<CalendarResponse> ToResponse(ScheduleDbContext db, CalendarSource s, SyncReport? report, CancellationToken ct) =>
        ToResponse(s, await db.Events.CountAsync(e => e.SourceId == s.Id, ct), report);

    private static CalendarResponse ToResponse(CalendarSource s, int eventCount, SyncReport? report) => new(
        s.Id, s.Name, CalendarUrl.Mask(s.Url), s.TimeZoneId, s.LastSyncedAt?.ToDateTimeOffset(), s.LastError,
        eventCount, s.UnresolvedLocations, s.PendingLocations, report);
}
