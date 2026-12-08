namespace LateNot.Notifications.Domain;

/// <summary>Where Telegram reminders go.</summary>
public interface INotificationChannel
{
    string Name { get; }

    /// <summary>Sends <paramref name="text"/> to the current user. Returns false when there is nowhere to send it yet (not linked).</summary>
    Task<bool> SendAsync(string text, CancellationToken ct = default);
}

/// <summary>Used when no channel is configured (e.g. no bot token): nothing is sent and nothing is logged as sent.</summary>
internal sealed class NullNotificationChannel : INotificationChannel
{
    public string Name => "none";

    public Task<bool> SendAsync(string text, CancellationToken ct = default) => Task.FromResult(false);
}
