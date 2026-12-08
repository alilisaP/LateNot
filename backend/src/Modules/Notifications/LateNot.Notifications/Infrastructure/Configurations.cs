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

internal sealed class PlanNoticeConfiguration : IEntityTypeConfiguration<PlanNotice>
{
    public void Configure(EntityTypeBuilder<PlanNotice> builder)
    {
        builder.ToTable("plan_notices");
        builder.HasKey(n => n.Id);
        builder.Property(n => n.Signature).HasMaxLength(500).IsRequired();
        builder.Ignore(n => n.Snapshot);
        builder.Ignore(n => n.History);
        // One baseline per occurrence of an event.
        builder.HasIndex(n => new { n.OwnerId, n.EventId, n.OccurrenceStart }).IsUnique();
    }
}

internal sealed class AlertNoticeConfiguration : IEntityTypeConfiguration<AlertNotice>
{
    public void Configure(EntityTypeBuilder<AlertNotice> builder)
    {
        builder.ToTable("alert_notices");
        builder.HasKey(n => n.Id);
        builder.Property(n => n.AlertId).HasMaxLength(200).IsRequired();
        builder.Property(n => n.Fingerprint).HasMaxLength(64).IsRequired();
        // One announcement per alert per user: alerts stay in the feed for weeks, and a daily trip must not repeat them every day.
        builder.HasIndex(n => new { n.OwnerId, n.AlertId }).IsUnique();
    }
}
