using System.Security.Cryptography;
using LateNot.SharedKernel;
using NodaTime;

namespace LateNot.Notifications.Domain;

/// <summary>Connects a user to their Telegram chat; trusted only after the one-time code is sent from it.</summary>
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

    public long? ChatId { get; private set; }

    public string? PendingCode { get; private set; }
    public Instant? PendingCodeExpiresAt { get; private set; }
    public Instant? LinkedAt { get; private set; }

    public bool IsLinked => ChatId is not null;

    /// <summary>A random code without look-alike characters.</summary>
    public static string NewCode()
    {
        const string alphabet = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
        return string.Create(8, alphabet, (span, chars) =>
        {
            for (var i = 0; i < span.Length; i++) span[i] = chars[RandomNumberGenerator.GetInt32(chars.Length)];
        });
    }

    /// <summary>Starts or restarts linking; an existing chat stays until it completes.</summary>
    public void IssueCode(string code, Instant now)
    {
        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("Code is required.", nameof(code));
        PendingCode = code.Trim().ToUpperInvariant();
        PendingCodeExpiresAt = now + CodeLifetime;
    }

    /// <summary>Binds the chat when the code matches and has not expired; a code works once.</summary>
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

    /// <summary>Forgets the chat and any pending code.</summary>
    public void Unlink()
    {
        ChatId = null;
        LinkedAt = null;
        PendingCode = null;
        PendingCodeExpiresAt = null;
    }

    /// <summary>True only for the linked chat; the bot ignores everything else.</summary>
    public bool IsAuthorized(long chatId) => ChatId == chatId;
}
