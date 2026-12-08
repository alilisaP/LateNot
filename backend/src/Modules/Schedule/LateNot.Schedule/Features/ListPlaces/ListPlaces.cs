using LateNot.Schedule.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace LateNot.Schedule.Features.ListPlaces;

internal static class ListPlacesEndpoint
{
    public static void Map(IEndpointRouteBuilder app) => app.MapGet("/places", Handle);

    private static async Task<IResult> Handle(ScheduleDbContext db, CancellationToken ct)
    {
        var places = await db.Places.AsNoTracking()
            .OrderBy(p => p.Name)
            .Select(p => new { Place = p, Events = db.Events.Count(e => e.PlaceId == p.Id) })
            .ToListAsync(ct);
        return Results.Ok(places.Select(x => PlaceResponse.From(x.Place) with { EventCount = x.Events }));
    }
}
