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
            .Where(e => e.StartUtc < toInstant && e.EndUtc > fromInstant)
            .OrderBy(e => e.StartUtc)
            .ToListAsync(ct);

        return Results.Ok(events.Select(EventResponse.From));
    }
}
