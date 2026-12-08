using LateNot.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace LateNot.Notifications.Infrastructure;

/// <summary>Stamps OwnerId on new personal entities. A copy of Schedule's interceptor: modules share no EF code.</summary>
internal sealed class OwnerStampingInterceptor(ICurrentUser currentUser) : SaveChangesInterceptor
{
    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Stamp(eventData.Context);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Stamp(eventData.Context);
        return ValueTask.FromResult(result);
    }

    private void Stamp(DbContext? context)
    {
        if (context is null) return;
        foreach (var entry in context.ChangeTracker.Entries<IOwnedByUser>().Where(e => e.State == EntityState.Added))
            entry.Property(nameof(IOwnedByUser.OwnerId)).CurrentValue = currentUser.UserId;
    }
}
