using LateNot.SharedKernel;

namespace LateNot.Schedule.Domain;

/// <summary>Per-user preferences (one row per owner). Created lazily on first save; <see cref="Defaults"/> applies until then.</summary>
public class UserSettings : IOwnedByUser
{
    public const int DefaultBufferMinutes = 5;
    public const int MaxBufferMinutes = 120;

    private UserSettings() { }

    public UserSettings(Guid? defaultOriginPlaceId, int bufferMinutes)
    {
        Id = Guid.NewGuid();
        DefaultOriginPlaceId = defaultOriginPlaceId;
        SetBuffer(bufferMinutes);
    }

    public Guid Id { get; private set; }
    public Guid OwnerId { get; private set; }

    /// <summary>Where journeys start when no explicit origin is given (typically home). Cleared if that place is deleted.</summary>
    public Guid? DefaultOriginPlaceId { get; private set; }

    /// <summary>Time to get out of the door, subtracted from the leave time.</summary>
    public int BufferMinutes { get; private set; }

    public void SetDefaultOrigin(Guid? placeId) => DefaultOriginPlaceId = placeId;

    public void SetBuffer(int minutes)
    {
        if (minutes is < 0 or > MaxBufferMinutes)
            throw new ArgumentOutOfRangeException(nameof(minutes), $"Buffer must be between 0 and {MaxBufferMinutes} minutes.");
        BufferMinutes = minutes;
    }
}
