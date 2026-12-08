using FluentValidation;
using LateNot.Schedule.Features.AddPlace;
using LateNot.Schedule.Infrastructure;
using LateNot.Schedule.Infrastructure.Calendars;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace LateNot.Schedule.Features.EditPlace;

/// <param name="Name">The place's own name when it has one ("Warsaw IT School"), otherwise null.</param>
public sealed record PlaceSearchResult(string DisplayName, string? Name, double Latitude, double Longitude);

/// <summary>Changing and removing places, and looking an address up to add one.</summary>
internal static class EditPlaceEndpoints
{
    public const int MaxResults = 5;

    public static void Map(IEndpointRouteBuilder app)
    {
        // Registered before {id}: "search" is not a Guid, so the two never clash.
        app.MapGet("/places/search", Search);
        app.MapPut("/places/{id:guid}", Update);
        app.MapDelete("/places/{id:guid}", Delete);
    }

    private static IResult NotFound() => Results.Problem(title: "Place not found.", statusCode: StatusCodes.Status404NotFound);

    /// <summary>
    /// The best few matches for a typed address or place name. This only answers when asked (a search button, not as you type):
    /// OpenStreetMap's geocoder allows about one request a second and does not permit autocomplete-style use.
    /// </summary>
    private static async Task<IResult> Search(string? q, IGeocoder geocoder, CancellationToken ct)
    {
        var query = q?.Trim();
        if (string.IsNullOrEmpty(query) || query.Length is < 3 or > 200)
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["q"] = ["Enter between 3 and 200 characters."] });

        try
        {
            var hits = await geocoder.SearchAsync(query, MaxResults, ct);
            return Results.Ok(hits.Take(MaxResults).Select(h => new PlaceSearchResult(h.DisplayName, h.Name, h.Latitude, h.Longitude)));
        }
        catch (GeocodingException)
        {
            return Results.Problem(
                title: "The address search is unavailable.", detail: "Try again in a moment, or enter the coordinates.", statusCode: StatusCodes.Status502BadGateway);
        }
    }

    private static async Task<IResult> Update(
        Guid id, AddPlaceRequest request, IValidator<AddPlaceRequest> validator, ScheduleDbContext db, CancellationToken ct)
    {
        if (validator.ToProblem(request) is { } problem) return problem;
        if (await db.Places.FirstOrDefaultAsync(p => p.Id == id, ct) is not { } place) return NotFound();

        place.Rename(request.Name);
        place.MoveTo(request.Latitude, request.Longitude);
        place.SetAddress(request.Address);
        await db.SaveChangesAsync(ct);

        var events = await db.Events.CountAsync(e => e.PlaceId == id, ct);
        return Results.Ok(PlaceResponse.From(place) with { EventCount = events });
    }

    /// <summary>
    /// A place that events happen at cannot be deleted: they would have nowhere to be. If it is the user's start place the setting is
    /// cleared by the database, and plans then say there is no start until another is chosen.
    /// </summary>
    private static async Task<IResult> Delete(Guid id, ScheduleDbContext db, CancellationToken ct)
    {
        if (await db.Places.FirstOrDefaultAsync(p => p.Id == id, ct) is not { } place) return NotFound();

        var events = await db.Events.CountAsync(e => e.PlaceId == id, ct);
        if (events > 0)
            return Results.Problem(
                title: "This place is in use.",
                detail: $"{events} {(events == 1 ? "event happens" : "events happen")} here. Change or delete {(events == 1 ? "it" : "them")} first.",
                statusCode: StatusCodes.Status409Conflict);

        db.Places.Remove(place);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }
}
