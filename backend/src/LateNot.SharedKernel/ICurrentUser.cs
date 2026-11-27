namespace LateNot.SharedKernel;

/// <summary>
/// The user on whose behalf the current request or job runs. Personal entities carry its
/// <see cref="UserId"/> as OwnerId and EF Core query filters compare against it.
/// </summary>
public interface ICurrentUser
{
    Guid UserId { get; }
}
