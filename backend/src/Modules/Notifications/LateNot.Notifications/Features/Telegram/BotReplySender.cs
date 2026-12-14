using LateNot.Notifications.Domain;
using Telegram.Bot;
using Telegram.Bot.Types.ReplyMarkups;

namespace LateNot.Notifications.Features.Telegram;

/// <summary>Sends replies, in parts when long, with the keyboard change they need.</summary>
internal sealed class BotReplySender(ITelegramBotClient bot)
{
    public static ReplyMarkup? MarkupFor(string reply) => reply == BotCommandHandler.ShareLocationPrompt
        ? new ReplyKeyboardMarkup(KeyboardButton.WithRequestLocation("Share my location")) { ResizeKeyboard = true, OneTimeKeyboard = true }
        : null;

    public static ReplyMarkup AfterLocation() => new ReplyKeyboardRemove();

    /// <summary>Long replies go out as several messages; the keyboard change rides on the last one.</summary>
    public async Task SendAsync(long chatId, string text, ReplyMarkup? markup, CancellationToken ct)
    {
        var parts = TelegramText.Split(text);
        for (var i = 0; i < parts.Count; i++)
            await bot.SendMessage(chatId, parts[i], replyMarkup: i == parts.Count - 1 ? markup : null, cancellationToken: ct);
    }
}
