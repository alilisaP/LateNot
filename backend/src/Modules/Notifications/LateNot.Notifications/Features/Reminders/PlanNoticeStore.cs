using LateNot.Notifications.Domain;
using LateNot.Notifications.Infrastructure;
using Microsoft.EntityFrameworkCore;
using NodaTime;

namespace LateNot.Notifications.Features.Reminders;

internal interface IPlanNoticeStore
{
    Task<PlanNotice?> GetAsync(Guid eventId, Instant occurrenceStart, CancellationToken ct = default);

    void Add(PlanNotice notice);

    Task SaveAsync(CancellationToken ct = default);
}

internal sealed class EfPlanNoticeStore(NotificationsDbContext db) : IPlanNoticeStore
{
    public Task<PlanNotice?> GetAsync(Guid eventId, Instant occurrenceStart, CancellationToken ct = default) =>
        db.PlanNotices.FirstOrDefaultAsync(n => n.EventId == eventId && n.OccurrenceStart == occurrenceStart, ct);

    public void Add(PlanNotice notice) => db.PlanNotices.Add(notice);

    public async Task SaveAsync(CancellationToken ct = default)
    {
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Another tick created it first; the next tick reads the stored one.
            foreach (var entry in db.ChangeTracker.Entries<PlanNotice>().Where(e => e.State == EntityState.Added).ToList())
                entry.State = EntityState.Detached;
        }
    }
}
