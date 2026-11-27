using LateNot.Schedule.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LateNot.Schedule.Infrastructure;

internal sealed class PlaceConfiguration : IEntityTypeConfiguration<Place>
{
    public void Configure(EntityTypeBuilder<Place> builder)
    {
        builder.ToTable("places");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Name).HasMaxLength(200).IsRequired();
        builder.Property(p => p.Address).HasMaxLength(500);
        builder.Property(p => p.Location).HasColumnType($"geometry(Point,{Place.SridWgs84})").IsRequired();
        builder.HasIndex(p => p.OwnerId);
        builder.HasIndex(p => p.Location).HasMethod("gist");
    }
}
