using LateNot.Notifications.Domain;
using Telegram.Bot;
using Telegram.Bot.Types.ReplyMarkups;

namespace LateNot.Notifications.Features.Telegram;

/// <summary>Sends the bot's replies: long ones in parts, and with the keyboard change they call for.</summary>
internal sealed class BotReplySender(ITelegramBotClient bot)
{
    /// <summary>The keyboard that goes with a reply: a one-tap "share my location" button for the reply to <c>/here</c>, otherwise none.</summary>
    public static ReplyMarkup? MarkupFor(string reply) => reply == BotCommandHandler.ShareLocationPrompt
        ? new ReplyKeyboardMarkup(KeyboardButton.WithRequestLocation("Share my location")) { ResizeKeyboard = true, OneTimeKeyboard = true }
        : null;

    /// <summary>The button is gone after use; the reply to a shared location makes sure it does not linger.</summary>
    public static ReplyMarkup AfterLocation() => new ReplyKeyboardRemove();

    /// <summary>
    /// Replies longer than Telegram allows (alert texts) go out as several messages; the keyboard change rides on the last one,
    /// so the button appears after the whole text has been read.
    /// </summary>
    public async Task SendAsync(long chatId, string text, ReplyMarkup? markup, CancellationToken ct)
    {
        var parts = TelegramText.Split(text);
        for (var i = 0; i < parts.Count; i++)
            await bot.SendMessage(chatId, parts[i], replyMarkup: i == parts.Count - 1 ? markup : null, cancellationToken: ct);
    }
}
