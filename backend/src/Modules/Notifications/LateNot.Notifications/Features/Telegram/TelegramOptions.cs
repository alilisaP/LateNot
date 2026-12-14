namespace LateNot.Notifications.Features.Telegram;

public sealed class TelegramOptions
{
    public const string SectionName = "Telegram";

    /// <summary>From @BotFather. A secret: never commit it.</summary>
    public string? BotToken { get; set; }
}
