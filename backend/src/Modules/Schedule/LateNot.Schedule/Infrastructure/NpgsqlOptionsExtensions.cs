using Npgsql.EntityFrameworkCore.PostgreSQL.Infrastructure;

namespace LateNot.Schedule.Infrastructure;

internal static class NpgsqlOptionsExtensions
{
    public static NpgsqlDbContextOptionsBuilder ConfigureScheduleMigrations(this NpgsqlDbContextOptionsBuilder builder)
        => builder.MigrationsHistoryTable("__EFMigrationsHistory", ScheduleDbContext.SchemaName);
}
