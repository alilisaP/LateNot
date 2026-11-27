using FluentValidation;
using LateNot.Schedule.Domain;
using LateNot.Schedule.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace LateNot.Schedule.Features.AddPlace;

public sealed record AddPlaceRequest(string Name, double Latitude, double Longitude, string? Address);

internal sealed class AddPlaceValidator : AbstractValidator<AddPlaceRequest>
{
    public AddPlaceValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Latitude).InclusiveBetween(-90, 90);
        RuleFor(x => x.Longitude).InclusiveBetween(-180, 180);
        RuleFor(x => x.Address).MaximumLength(500);
    }
}

internal static class AddPlaceEndpoint
{
    public static void Map(IEndpointRouteBuilder app) => app.MapPost("/places", Handle);

    private static async Task<IResult> Handle(
        AddPlaceRequest request, IValidator<AddPlaceRequest> validator, ScheduleDbContext db, CancellationToken ct)
    {
        if (validator.ToProblem(request) is { } problem) return problem;

        var place = new Place(request.Name, request.Latitude, request.Longitude, request.Address);
        db.Places.Add(place);
        await db.SaveChangesAsync(ct);

        return Results.Json(PlaceResponse.From(place), statusCode: StatusCodes.Status201Created);
    }
}
