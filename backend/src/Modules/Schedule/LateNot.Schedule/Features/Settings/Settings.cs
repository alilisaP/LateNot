using FluentValidation;
using LateNot.Schedule.Domain;
using LateNot.Schedule.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;

namespace LateNot.Schedule.Features.Settings;

public sealed record SettingsRequest(Guid? DefaultOriginPlaceId, int BufferMinutes);

public sealed record SettingsResponse(Guid? DefaultOriginPlaceId, int BufferMinutes);

internal sealed class SettingsValidator : AbstractValidator<SettingsRequest>
{
    public SettingsValidator()
    {
        RuleFor(x => x.BufferMinutes).InclusiveBetween(0, UserSettings.MaxBufferMinutes);
    }
}

internal static class SettingsEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapGet("/settings", Get);
        app.MapPut("/settings", Put);
    }

    private static async Task<IResult> Get(ScheduleDbContext db, CancellationToken ct)
    {
        var settings = await db.UserSettings.AsNoTracking().SingleOrDefaultAsync(ct);
        return Results.Ok(settings is null
            ? new SettingsResponse(null, UserSettings.DefaultBufferMinutes)
            : new SettingsResponse(settings.DefaultOriginPlaceId, settings.BufferMinutes));
    }

    private static async Task<IResult> Put(
        SettingsRequest request, IValidator<SettingsRequest> validator, ScheduleDbContext db, CancellationToken ct)
    {
        if (validator.ToProblem(request) is { } problem) return problem;

        // The Place query filter means another user's place id is reported as not found.
        if (request.DefaultOriginPlaceId is { } placeId && !await db.Places.AnyAsync(p => p.Id == placeId, ct))
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                [nameof(SettingsRequest.DefaultOriginPlaceId)] = ["Place not found."],
            });

        var settings = await db.UserSettings.SingleOrDefaultAsync(ct);
        if (settings is null)
            db.UserSettings.Add(settings = new UserSettings(request.DefaultOriginPlaceId, request.BufferMinutes));
        else
        {
            settings.SetDefaultOrigin(request.DefaultOriginPlaceId);
            settings.SetBuffer(request.BufferMinutes);
        }

        await db.SaveChangesAsync(ct);
        return Results.Ok(new SettingsResponse(settings.DefaultOriginPlaceId, settings.BufferMinutes));
    }
}
