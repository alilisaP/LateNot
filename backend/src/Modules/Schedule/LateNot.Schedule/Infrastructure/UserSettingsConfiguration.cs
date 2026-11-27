using LateNot.Schedule.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LateNot.Schedule.Infrastructure;

internal sealed class UserSettingsConfiguration : IEntityTypeConfiguration<UserSettings>
{
    public void Configure(EntityTypeBuilder<UserSettings> builder)
    {
        builder.ToTable("user_settings", t =>
            t.HasCheckConstraint("ck_user_settings_buffer", $"\"BufferMinutes\" BETWEEN 0 AND {UserSettings.MaxBufferMinutes}"));
        builder.HasKey(s => s.Id);
        builder.HasIndex(s => s.OwnerId).IsUnique();
        builder.HasOne<Place>().WithMany().HasForeignKey(s => s.DefaultOriginPlaceId).OnDelete(DeleteBehavior.SetNull);
    }
}
