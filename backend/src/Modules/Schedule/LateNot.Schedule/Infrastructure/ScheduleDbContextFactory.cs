using LateNot.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace LateNot.Schedule.Infrastructure;

/// <summary>Design-time only (dotnet ef). The connection string is never used to generate migrations.</summary>
internal sealed class ScheduleDbContextFactory : IDesignTimeDbContextFactory<ScheduleDbContext>
{
    public ScheduleDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("LATENOT_DESIGN_CONNECTION")
            ?? "Host=localhost;Database=latenot;Username=latenot;Password=design-time-only";
        var options = new DbContextOptionsBuilder<ScheduleDbContext>()
            .UseNpgsql(connectionString, o => o.UseNetTopologySuite().UseNodaTime().ConfigureScheduleMigrations())
            .Options;
        return new ScheduleDbContext(options, new DesignTimeUser());
    }

    private sealed class DesignTimeUser : ICurrentUser
    {
        public Guid UserId => Guid.Empty;
    }
}
