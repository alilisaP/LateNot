using LateNot.Schedule.Domain;
using LateNot.Schedule.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using NodaTime;

namespace LateNot.Schedule.Features.ListEvents;

internal static class ListEventsEndpoint
{
    private static readonly TimeSpan MaxRange = TimeSpan.FromDays(366);

    public static void Map(IEndpointRouteBuilder app) => app.MapGet("/events", Handle);

    /// <summary>Events overlapping [from, to).</summary>
    private static async Task<IResult> Handle(DateTimeOffset from, DateTimeOffset to, ScheduleDbContext db, CancellationToken ct)
    {
        if (to <= from)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["to"] = ["'to' must be after 'from'."] });
        if (to - from > MaxRange)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["to"] = ["The range may not exceed 366 days."] });

        var fromInstant = Instant.FromDateTimeOffset(from);
        var toInstant = Instant.FromDateTimeOffset(to);

        var events = await db.Events.AsNoTracking()
            .Include(e => e.Place)
            // A series can only have occurrences in the window if it began before the window ends.
            .Where(e => e.StartUtc < toInstant && (e.RecurrenceRule != null || e.EndUtc > fromInstant))
            .ToListAsync(ct);

        var occurrences = events
            .SelectMany(e => OverlappingOccurrences(e, fromInstant, toInstant).Select(o => EventResponse.From(e, o)))
            .OrderBy(r => r.StartUtc)
            .ThenBy(r => r.Title);

        return Results.Ok(occurrences);
    }

    /// <summary>Occurrences that overlap the window, including one that started before it and is still running.</summary>
    private static IEnumerable<Occurrence> OverlappingOccurrences(Event e, Instant from, Instant to)
    {
        var length = e.EndUtc - e.StartUtc;
        return e.OccurrencesBetween(from - length, to).Where(o => o.End > from);
    }
}
