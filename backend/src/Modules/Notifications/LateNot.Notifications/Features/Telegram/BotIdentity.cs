using Telegram.Bot;

namespace LateNot.Notifications.Features.Telegram;

/// <summary>The bot's identity, for a link that opens Telegram with the code filled in.</summary>
internal interface IBotIdentity
{
    bool Configured { get; }

    /// <summary>The bot's username, or null when unknown.</summary>
    Task<string?> UsernameAsync(CancellationToken ct = default);
}

internal sealed class NoBotIdentity : IBotIdentity
{
    public bool Configured => false;
    public Task<string?> UsernameAsync(CancellationToken ct = default) => Task.FromResult<string?>(null);
}

/// <summary>Asks Telegram once for the username and remembers it.</summary>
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
            // Telegram unreachable: no link this time.
        }
        return _username;
    }
}
