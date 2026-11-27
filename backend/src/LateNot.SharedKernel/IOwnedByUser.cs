namespace LateNot.SharedKernel;

/// <summary>
/// Marks a personal entity. Its <see cref="OwnerId"/> is stamped from <see cref="ICurrentUser"/>
/// on insert and used by each module's EF Core global query filter.
/// </summary>
public interface IOwnedByUser
{
    Guid OwnerId { get; }
}
