using LateNot.Notifications.Domain;
using LateNot.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace LateNot.Notifications.Infrastructure;

public class NotificationsDbContext(DbContextOptions<NotificationsDbContext> options, ICurrentUser currentUser)
    : DbContext(options)
{
    public const string SchemaName = "notifications";

    public DbSet<TelegramLink> TelegramLinks => Set<TelegramLink>();
    public DbSet<NotificationLogEntry> NotificationLog => Set<NotificationLogEntry>();
    public DbSet<PlanNotice> PlanNotices => Set<PlanNotice>();
    public DbSet<AlertNotice> AlertNotices => Set<AlertNotice>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(SchemaName);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(NotificationsDbContext).Assembly);

        modelBuilder.Entity<TelegramLink>().HasQueryFilter(l => l.OwnerId == currentUser.UserId);
        modelBuilder.Entity<NotificationLogEntry>().HasQueryFilter(l => l.OwnerId == currentUser.UserId);
        modelBuilder.Entity<PlanNotice>().HasQueryFilter(n => n.OwnerId == currentUser.UserId);
        modelBuilder.Entity<AlertNotice>().HasQueryFilter(n => n.OwnerId == currentUser.UserId);
    }
}
