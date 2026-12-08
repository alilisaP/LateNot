using LateNot.Schedule.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LateNot.Schedule.Infrastructure;

internal sealed class EventConfiguration : IEntityTypeConfiguration<Event>
{
    public void Configure(EntityTypeBuilder<Event> builder)
    {
        builder.ToTable("events", t =>
            t.HasCheckConstraint("ck_events_end_after_start", "\"EndUtc\" > \"StartUtc\""));
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Title).HasMaxLength(200).IsRequired();
        builder.Property(e => e.TimeZoneId).HasMaxLength(64).IsRequired();
        builder.Property(e => e.Notes).HasMaxLength(2000);
        builder.Property(e => e.RecurrenceRule).HasMaxLength(500);
        builder.Ignore(e => e.IsRecurring);
        builder.Ignore(e => e.IsImported);
        builder.Property(e => e.ExternalId).HasMaxLength(500);
        // One imported event per feed entry: repeated syncs update it instead of duplicating it.
        builder.HasIndex(e => new { e.OwnerId, e.SourceId, e.ExternalId }).IsUnique().HasFilter("\"SourceId\" IS NOT NULL");
        builder.HasOne(e => e.Place).WithMany().HasForeignKey(e => e.PlaceId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(e => new { e.OwnerId, e.StartUtc });
    }
}
