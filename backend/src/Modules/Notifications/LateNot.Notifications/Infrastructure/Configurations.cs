using LateNot.Notifications.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LateNot.Notifications.Infrastructure;

internal sealed class TelegramLinkConfiguration : IEntityTypeConfiguration<TelegramLink>
{
    public void Configure(EntityTypeBuilder<TelegramLink> builder)
    {
        builder.ToTable("telegram_links");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.PendingCode).HasMaxLength(16);
        builder.Ignore(l => l.IsLinked);
        builder.HasIndex(l => l.OwnerId).IsUnique();
        builder.HasIndex(l => l.ChatId);
    }
}

internal sealed class NotificationLogEntryConfiguration : IEntityTypeConfiguration<NotificationLogEntry>
{
    public void Configure(EntityTypeBuilder<NotificationLogEntry> builder)
    {
        builder.ToTable("notification_log");
        builder.HasKey(e => e.Id);
        builder.Property(e => e.Stage).HasConversion<int>();
        builder.Property(e => e.Channel).HasMaxLength(32).IsRequired();
        builder.Property(e => e.Message).HasMaxLength(4000).IsRequired();
        builder.Property(e => e.OccurrenceStart).HasDefaultValue(NotificationLogEntry.LegacyOccurrence);
        // Idempotency: one reminder per stage per occurrence (per owner, since events are owned).
        builder.HasIndex(e => new { e.OwnerId, e.EventId, e.OccurrenceStart, e.Stage }).IsUnique();
    }
}
