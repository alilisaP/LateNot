using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace LateNot.Schedule.Infrastructure;

internal static class NpgsqlOptionsExtensions
{
    /// <summary>Keeps this module's migration history in its own schema.</summary>
    public static NpgsqlDbContextOptionsBuilder ConfigureScheduleMigrations(this NpgsqlDbContextOptionsBuilder builder)
        => builder.MigrationsHistoryTable("__EFMigrationsHistory", ScheduleDbContext.SchemaName);
}
