using LateNot.Notifications.Domain;
using LateNot.Notifications.Infrastructure;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using NodaTime;

namespace LateNot.Notifications.Features.Telegram;

public sealed record LinkCodeResponse(string Code, DateTimeOffset ExpiresAt, string SendToBot);

internal static class LinkTelegramEndpoint
{
    public static void Map(IEndpointRouteBuilder app) => app.MapPost("/notifications/telegram/link", Handle);

    /// <summary>Issues a one-time code. The user proves they own the app by sending <c>/start CODE</c> to the bot.</summary>
    private static async Task<IResult> Handle(NotificationsDbContext db, IClock clock, CancellationToken ct)
    {
        var now = clock.GetCurrentInstant();
        var code = TelegramLink.NewCode();

        var link = await db.TelegramLinks.SingleOrDefaultAsync(ct);
        if (link is null) db.TelegramLinks.Add(link = new TelegramLink(code, now));
        else link.IssueCode(code, now);

        await db.SaveChangesAsync(ct);
        return Results.Ok(new LinkCodeResponse(code, link.PendingCodeExpiresAt!.Value.ToDateTimeOffset(), $"/start {code}"));
    }
}
