using LateNot.SharedKernel;

namespace LateNot.Api;

/// <summary>Single-user mode: always the seeded owner. Replace with a JWT/cookie-backed implementation later.</summary>
internal sealed class FixedCurrentUser : ICurrentUser
{
    public static readonly Guid OwnerId = Guid.Parse("00000000-0000-0000-0000-000000000001");

    public Guid UserId => OwnerId;
}
