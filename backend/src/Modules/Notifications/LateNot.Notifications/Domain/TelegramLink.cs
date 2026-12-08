using System.Security.Cryptography;
using LateNot.SharedKernel;
using NodaTime;

namespace LateNot.Notifications.Domain;

/// <summary>
/// Connects a user to their Telegram chat. The chat is trusted only after the user proves they control
/// the app by sending the one-time code it issued, so a stranger who finds the bot cannot claim it.
/// </summary>
public class TelegramLink : IOwnedByUser
{
    public static readonly Duration CodeLifetime = Duration.FromMinutes(10);

    private TelegramLink() { }

    public TelegramLink(string code, Instant now)
    {
        Id = Guid.NewGuid();
        IssueCode(code, now);
    }

    public Guid Id { get; private set; }
    public Guid OwnerId { get; private set; }

    /// <summary>Telegram chat id once linked; null while only a code is pending.</summary>
    public long? ChatId { get; private set; }

    public string? PendingCode { get; private set; }
    public Instant? PendingCodeExpiresAt { get; private set; }
    public Instant? LinkedAt { get; private set; }

    public bool IsLinked => ChatId is not null;

    /// <summary>A new random code, e.g. <c>K7M2QX9D</c> (no look-alike characters).</summary>
    public static string NewCode()
    {
        const string alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
        return string.Create(8, alphabet, (span, chars) =>
        {
            for (var i = 0; i < span.Length; i++) span[i] = chars[RandomNumberGenerator.GetInt32(chars.Length)];
        });
    }

    /// <summary>Starts (or restarts) linking: replaces any pending code and keeps an existing chat until it completes.</summary>
    public void IssueCode(string code, Instant now)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("Code is required.", nameof(code));
        PendingCode = code.Trim().ToUpperInvariant();
        PendingCodeExpiresAt = now + CodeLifetime;
    }

    /// <summary>Binds <paramref name="chatId"/> when <paramref name="code"/> matches and is unexpired. A code works once.</summary>
    public bool TryComplete(string? code, long chatId, Instant now)
    {
        if (PendingCode is null || PendingCodeExpiresAt is null || string.IsNullOrWhiteSpace(code)) return false;
        if (now > PendingCodeExpiresAt) return false;
        if (!CryptographicOperations.FixedTimeEquals(
                System.Text.Encoding.UTF8.GetBytes(PendingCode),
                System.Text.Encoding.UTF8.GetBytes(code.Trim().ToUpperInvariant())))
            return false;

        ChatId = chatId;
        LinkedAt = now;
        PendingCode = null;
        PendingCodeExpiresAt = null;
        return true;
    }

    /// <summary>Forgets the chat and any pending code. The bot stops answering that chat until it is linked again.</summary>
    public void Unlink()
    {
        ChatId = null;
        LinkedAt = null;
        PendingCode = null;
        PendingCodeExpiresAt = null;
    }

    /// <summary>True only for the linked chat. Everything else must be ignored by the bot.</summary>
    public bool IsAuthorized(long chatId) => ChatId == chatId;
}
