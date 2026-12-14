using LateNot.Notifications.Domain;
using LateNot.Notifications.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using NodaTime;

namespace LateNot.Notifications.Features.Telegram;

public sealed record LinkCodeResponse(string Code, DateTimeOffset ExpiresAt, string SendToBot, string? DeepLink = null);

public sealed record TelegramStatusResponse(bool BotConfigured, string? BotUsername, bool Linked, DateTimeOffset? LinkedAt);

internal static class LinkTelegramEndpoint
{
    public static void Map(IEndpointRouteBuilder app)
    {
        app.MapPost("/notifications/telegram/link", Handle);
        app.MapGet("/notifications/telegram", Status);
        app.MapDelete("/notifications/telegram", Unlink);
    }

    private static async Task<IResult> Status(NotificationsDbContext db, IBotIdentity bot, CancellationToken ct)
    {
        var link = await db.TelegramLinks.AsNoTracking().SingleOrDefaultAsync(ct);
        return Results.Ok(new TelegramStatusResponse(
            bot.Configured, bot.Configured ? await bot.UsernameAsync(ct) : null, link?.IsLinked ?? false, link?.LinkedAt?.ToDateTimeOffset()));
    }

    private static async Task<IResult> Unlink(NotificationsDbContext db, CancellationToken ct)
    {
        var link = await db.TelegramLinks.SingleOrDefaultAsync(ct);
        if (link is null || !link.IsLinked) return Results.NoContent();

        link.Unlink();
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> Handle(NotificationsDbContext db, IClock clock, IBotIdentity bot, CancellationToken ct)
    {
        var now = clock.GetCurrentInstant();
        var code = TelegramLink.NewCode();

        var link = await db.TelegramLinks.SingleOrDefaultAsync(ct);
        if (link is null) db.TelegramLinks.Add(link = new TelegramLink(code, now));
        else link.IssueCode(code, now);

        await db.SaveChangesAsync(ct);
        var username = bot.Configured ? await bot.UsernameAsync(ct) : null;
        return Results.Ok(new LinkCodeResponse(
            code, link.PendingCodeExpiresAt!.Value.ToDateTimeOffset(), $"/start {code}",
            username is null ? null : $"https://t.me/{username}?start={code}"));
    }
}
