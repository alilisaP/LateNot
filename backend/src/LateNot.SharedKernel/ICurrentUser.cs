namespace LateNot.SharedKernel;

/// <summary>The user the current request or job runs for; personal entities carry its id as OwnerId.</summary>
public interface ICurrentUser
{
    Guid UserId { get; }
}
