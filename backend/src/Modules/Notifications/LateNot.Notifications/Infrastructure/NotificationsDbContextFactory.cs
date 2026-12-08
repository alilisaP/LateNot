using LateNot.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace LateNot.Notifications.Infrastructure;

/// <summary>Design-time only (dotnet ef); the connection string is never used to generate migrations.</summary>
internal sealed class NotificationsDbContextFactory : IDesignTimeDbContextFactory<NotificationsDbContext>
{
    public NotificationsDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<NotificationsDbContext>()
            .UseNpgsql("Host=localhost;Database=latenot;Username=latenot;Password=design-time-only",
                o => o.UseNodaTime().MigrationsHistoryTable("__EFMigrationsHistory", NotificationsDbContext.SchemaName))
            .Options;
        return new NotificationsDbContext(options, new DesignTimeUser());
    }

    private sealed class DesignTimeUser : ICurrentUser
    {
        public Guid UserId => Guid.Empty;
    }
}
