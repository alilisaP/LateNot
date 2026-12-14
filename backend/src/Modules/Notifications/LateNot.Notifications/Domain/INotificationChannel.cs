namespace LateNot.Notifications.Domain;

public interface INotificationChannel
{
    string Name { get; }

    /// <summary>Sends text to the current user; false when nothing is linked yet.</summary>
    Task<bool> SendAsync(string text, CancellationToken ct = default);
}

/// <summary>Used when no channel is configured: nothing is sent or logged.</summary>
internal sealed class NullNotificationChannel : INotificationChannel
{
    public string Name => "none";

    public Task<bool> SendAsync(string text, CancellationToken ct = default) => Task.FromResult(false);
}
