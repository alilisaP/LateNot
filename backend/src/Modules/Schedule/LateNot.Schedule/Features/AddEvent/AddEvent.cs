using FluentValidation;
using LateNot.Schedule.Domain;
using LateNot.Schedule.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using NodaTime;

namespace LateNot.Schedule.Features.AddEvent;

public sealed record AddEventRequest(
    string Title,
    Guid PlaceId,
    DateTimeOffset Start,
    DateTimeOffset End,
    string TimeZoneId,
    int ArriveEarlyMinutes = 0,
    string? Notes = null,
    string? RecurrenceRule = null);

internal sealed class AddEventValidator : AbstractValidator<AddEventRequest>
{
    public AddEventValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(200);
        RuleFor(x => x.PlaceId).NotEmpty();
        RuleFor(x => x.End).GreaterThan(x => x.Start).WithMessage("End must be after Start.");
        RuleFor(x => x.TimeZoneId).NotEmpty().MaximumLength(64)
            .Must(id => DateTimeZoneProviders.Tzdb.GetZoneOrNull(id) is not null)
            .WithMessage("Unknown time zone. Use an IANA id such as 'Europe/Warsaw'.");
        RuleFor(x => x.ArriveEarlyMinutes).InclusiveBetween(0, 240);
        RuleFor(x => x.Notes).MaximumLength(2000);
        RuleFor(x => x.RecurrenceRule).MaximumLength(500)
            .Must(r => OccurrenceExpander.Validate(r!.Trim().StartsWith("RRULE:", StringComparison.OrdinalIgnoreCase) ? r.Trim()[6..] : r) is null)
            .WithMessage("Invalid recurrence rule. Use an iCalendar RRULE such as 'FREQ=WEEKLY;BYDAY=MO,WE' (daily or less frequent).")
            .When(x => !string.IsNullOrWhiteSpace(x.RecurrenceRule));
    }
}

internal static class AddEventEndpoint
{
    public static void Map(IEndpointRouteBuilder app) => app.MapPost("/events", Handle);

    private static async Task<IResult> Handle(
        AddEventRequest request, IValidator<AddEventRequest> validator, ScheduleDbContext db, CancellationToken ct)
    {
        if (validator.ToProblem(request) is { } problem) return problem;

        // The owner query filter also applies here: another user's place is "not found".
        var place = await db.Places.FirstOrDefaultAsync(p => p.Id == request.PlaceId, ct);
        if (place is null)
            return Results.Problem(title: "Place not found.", statusCode: StatusCodes.Status404NotFound);

        var evt = new Event(
            request.Title, place.Id,
            Instant.FromDateTimeOffset(request.Start), Instant.FromDateTimeOffset(request.End),
            request.TimeZoneId, request.ArriveEarlyMinutes, request.Notes, request.RecurrenceRule);
        db.Events.Add(evt);
        await db.SaveChangesAsync(ct);

        return Results.Json(EventResponse.From(evt), statusCode: StatusCodes.Status201Created);
    }
}
