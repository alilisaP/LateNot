using LateNot.Notifications.Domain;
using LateNot.Notifications.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Telegram.Bot;

namespace LateNot.Notifications.Features.Telegram;

internal sealed class TelegramNotificationChannel(ITelegramBotClient bot, NotificationsDbContext db) : INotificationChannel
{
    public string Name => "telegram";

    public async Task<bool> SendAsync(string text, CancellationToken ct = default)
    {
        var chatId = await db.TelegramLinks.AsNoTracking().Select(l => l.ChatId).SingleOrDefaultAsync(ct);
        if (chatId is null) return false; // not linked yet

        foreach (var part in TelegramText.Split(text))
            await bot.SendMessage(chatId.Value, part, cancellationToken: ct);
        return true;
    }
}
