namespace LateNot.SharedKernel;

/// <summary>A personal entity: OwnerId is stamped on insert and used by the global query filter.</summary>
public interface IOwnedByUser
{
    Guid OwnerId { get; }
}
