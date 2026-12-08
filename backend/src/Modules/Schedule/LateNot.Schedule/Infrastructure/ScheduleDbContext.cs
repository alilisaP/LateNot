using LateNot.Schedule.Domain;
using LateNot.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace LateNot.Schedule.Infrastructure;

public class ScheduleDbContext(DbContextOptions<ScheduleDbContext> options, ICurrentUser currentUser)
    : DbContext(options)
{
    public const string SchemaName = "schedule";

    public DbSet<Place> Places => Set<Place>();
    public DbSet<Event> Events => Set<Event>();
    public DbSet<UserSettings> UserSettings => Set<UserSettings>();
    public DbSet<CalendarSource> CalendarSources => Set<CalendarSource>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(SchemaName);
        modelBuilder.HasPostgresExtension("postgis");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ScheduleDbContext).Assembly);

        // Evaluated per context instance, so each request/job only sees its own user's rows.
        modelBuilder.Entity<Place>().HasQueryFilter(p => p.OwnerId == currentUser.UserId);
        modelBuilder.Entity<Event>().HasQueryFilter(e => e.OwnerId == currentUser.UserId);
        modelBuilder.Entity<CalendarSource>().HasQueryFilter(s => s.OwnerId == currentUser.UserId);
        modelBuilder.Entity<UserSettings>().HasQueryFilter(s => s.OwnerId == currentUser.UserId);
    }
}
