using LateNot.Schedule.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LateNot.Schedule.Infrastructure.Calendars;

internal sealed class CalendarSourceConfiguration : IEntityTypeConfiguration<CalendarSource>
{
    public void Configure(EntityTypeBuilder<CalendarSource> builder)
    {
        builder.ToTable("calendar_sources");
        builder.HasKey(s => s.Id);
        builder.Property(s => s.Name).HasMaxLength(200).IsRequired();
        builder.Property(s => s.Url).HasMaxLength(2000).IsRequired();
        builder.Property(s => s.TimeZoneId).HasMaxLength(64).IsRequired();
        builder.Property(s => s.LastError).HasMaxLength(500);
        builder.HasIndex(s => s.OwnerId);
    }
}
