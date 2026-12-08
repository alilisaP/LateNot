using FluentValidation;
using LateNot.Schedule.Domain;
using LateNot.Schedule.Features.AddEvent;
using LateNot.Schedule.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using NodaTime;

namespace LateNot.Schedule.Features.EditEvent;

/// <summary>
/// Reading, changing and removing events. A series can be changed or removed as a whole, or one date of it at a time
/// ("just this one"): that date is skipped, and for a change a new one-off event takes its place. Events imported from a
/// calendar feed are read-only here, because the next sync would undo any change.
/// </summary>
internal static class EditEventEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/events/{id:guid}", Get);
        app.MapPut("/events/{id:guid}", UpdateSeries);
        app.MapDelete("/events/{id:guid}", Delete);

        // {start} is the start of one occurrence, as returned by GET /events (use the UTC form: 2026-12-08T09:15:00Z).
        app.MapPut("/events/{id:guid}/occurrences/{start}", EditOccurrence);
        app.MapDelete("/events/{id:guid}/occurrences/{start}", SkipOccurrence);
    }

    private static IResult NotFound() => Results.Problem(title: "Event not found.", statusCode: StatusCodes.Status404NotFound);

    private static IResult Imported() => Results.Problem(
        title: "This event comes from a linked calendar.",
        detail: "The next sync would undo the change. Change it in that calendar, or unlink the calendar and keep its events.",
        statusCode: StatusCodes.Status409Conflict);

    private static Task<Event?> Load(ScheduleDbContext db, Guid id, CancellationToken ct) =>
        db.Events.Include(e => e.Place).FirstOrDefaultAsync(e => e.Id == id, ct);

    private static async Task<IResult> Get(Guid id, ScheduleDbContext db, CancellationToken ct) =>
        await Load(db, id, ct) is { } evt ? Results.Ok(EventResponse.From(evt)) : NotFound();

    /// <summary>Changes the event itself: a one-off, or every occurrence of a series.</summary>
    private static async Task<IResult> UpdateSeries(
        Guid id, AddEventRequest request, IValidator<AddEventRequest> validator, ScheduleDbContext db, CancellationToken ct)
    {
        if (validator.ToProblem(request) is { } problem) return problem;
        if (await Load(db, id, ct) is not { } evt) return NotFound();
        if (evt.IsImported) return Imported();

        var place = await db.Places.FirstOrDefaultAsync(p => p.Id == request.PlaceId, ct);
        if (place is null) return Results.Problem(title: "Place not found.", statusCode: StatusCodes.Status404NotFound);

        evt.Update(
            request.Title, place.Id, Instant.FromDateTimeOffset(request.Start), Instant.FromDateTimeOffset(request.End),
            request.TimeZoneId, request.ArriveEarlyMinutes, request.Notes, request.RecurrenceRule);
        await db.SaveChangesAsync(ct);

        return Results.Ok(EventResponse.From(new EventWithPlace(evt, place)));
    }

    /// <summary>Just this one: the date is skipped in the series, and a new one-off event with the given details takes its place.</summary>
    private static async Task<IResult> EditOccurrence(
        Guid id, DateTimeOffset start, AddEventRequest request, IValidator<AddEventRequest> validator, ScheduleDbContext db, CancellationToken ct)
    {
        if (validator.ToProblem(request) is { } problem) return problem;
        if (!string.IsNullOrWhiteSpace(request.RecurrenceRule))
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["recurrenceRule"] = ["A single occurrence cannot repeat."] });

        if (await Load(db, id, ct) is not { } evt) return NotFound();
        if (evt.IsImported) return Imported();
        if (!evt.IsRecurring)
            return Results.Problem(title: "This event does not repeat.", detail: "Change the event itself with PUT /events/{id}.", statusCode: StatusCodes.Status409Conflict);

        var place = await db.Places.FirstOrDefaultAsync(p => p.Id == request.PlaceId, ct);
        if (place is null) return Results.Problem(title: "Place not found.", statusCode: StatusCodes.Status404NotFound);

        try
        {
            evt.ExcludeOccurrence(Instant.FromDateTimeOffset(start));
        }
        catch (ArgumentException)
        {
            return NotAnOccurrence();
        }

        var replacement = new Event(
            request.Title, place.Id, Instant.FromDateTimeOffset(request.Start), Instant.FromDateTimeOffset(request.End),
            request.TimeZoneId, request.ArriveEarlyMinutes, request.Notes);
        db.Events.Add(replacement);
        await db.SaveChangesAsync(ct); // one save: the skip and the replacement happen together or not at all

        return Results.Json(EventResponse.From(new EventWithPlace(replacement, place)), statusCode: StatusCodes.Status201Created);
    }

    private static IResult NotAnOccurrence() => Results.Problem(
        title: "That is not an occurrence of this event.", detail: "Use the start time of an occurrence as listed by GET /events.", statusCode: StatusCodes.Status404NotFound);

    private static async Task<IResult> Delete(Guid id, ScheduleDbContext db, CancellationToken ct)
    {
        if (await Load(db, id, ct) is not { } evt) return NotFound();
        if (evt.IsImported) return Imported();

        db.Events.Remove(evt);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    /// <summary>Just this one: the date is skipped. For an event that does not repeat, its only occurrence is the event, so it is deleted.</summary>
    private static async Task<IResult> SkipOccurrence(Guid id, DateTimeOffset start, ScheduleDbContext db, CancellationToken ct)
    {
        if (await Load(db, id, ct) is not { } evt) return NotFound();
        if (evt.IsImported) return Imported();

        if (!evt.IsRecurring)
        {
            if (evt.StartUtc != Instant.FromDateTimeOffset(start)) return NotAnOccurrence();
            db.Events.Remove(evt);
        }
        else
        {
            try
            {
                evt.ExcludeOccurrence(Instant.FromDateTimeOffset(start));
            }
            catch (ArgumentException)
            {
                return NotAnOccurrence();
            }
        }

        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }
}
