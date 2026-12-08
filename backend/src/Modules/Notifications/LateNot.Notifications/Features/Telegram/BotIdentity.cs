using Telegram.Bot;

namespace LateNot.Notifications.Features.Telegram;

/// <summary>Who the bot is, so the app can offer a link that opens Telegram with the linking code already filled in.</summary>
internal interface IBotIdentity
{
    /// <summary>Whether a bot token is configured at all (without one the API runs but sends no reminders).</summary>
    bool Configured { get; }

    /// <summary>The bot's @username, or null when unknown or unreachable (then only the manual instructions are shown).</summary>
    Task<string?> UsernameAsync(CancellationToken ct = default);
}

internal sealed class NoBotIdentity : IBotIdentity
{
    public bool Configured => false;
    public Task<string?> UsernameAsync(CancellationToken ct = default) => Task.FromResult<string?>(null);
}

/// <summary>Asks Telegram once for the bot's username and remembers it; a failed attempt is simply tried again next time.</summary>
internal sealed class TelegramBotIdentity(ITelegramBotClient bot) : IBotIdentity
{
    private string? _username;

    public bool Configured => true;

    public async Task<string?> UsernameAsync(CancellationToken ct = default)
    {
        if (_username is not null) return _username;
        try
        {
            _username = (await bot.GetMe(ct)).Username;
        }
        catch (Exception) when (!ct.IsCancellationRequested)
        {
            // Telegram unreachable: no deep link this time; the next request tries again.
        }
        return _username;
    }
}
