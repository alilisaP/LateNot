namespace LateNot.Notifications.Features.Telegram;

public sealed class TelegramOptions
{
    public const string SectionName = "Telegram";

    /// <summary>From @BotFather. A secret: set it with user-secrets or an environment variable, never in a committed file.</summary>
    public string? BotToken { get; set; }
}
