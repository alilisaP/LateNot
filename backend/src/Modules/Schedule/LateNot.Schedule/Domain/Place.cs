using LateNot.SharedKernel;
using NetTopologySuite.Geometries;

namespace LateNot.Schedule.Domain;

public class Place : IOwnedByUser
{
    public const int SridWgs84 = 4326;

    private Place() { }

    public Place(string name, double latitude, double longitude, string? address = null)
    {
        Id = Guid.NewGuid();
        Rename(name);
        MoveTo(latitude, longitude);
        Address = address;
    }

    public Guid Id { get; private set; }
    public Guid OwnerId { get; private set; }
    public string Name { get; private set; } = null!;
    public Point Location { get; private set; } = null!;
    public string? Address { get; private set; }

    public void Rename(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Place name is required.", nameof(name));
        Name = name.Trim();
    }

    public void SetAddress(string? address) => Address = string.IsNullOrWhiteSpace(address) ? null : address.Trim();

    public void MoveTo(double latitude, double longitude)
    {
        if (latitude is < -90 or > 90)
            throw new ArgumentOutOfRangeException(nameof(latitude));
        if (longitude is < -180 or > 180)
            throw new ArgumentOutOfRangeException(nameof(longitude));
        // PostGIS and NetTopologySuite use X = longitude, Y = latitude.
        Location = new Point(longitude, latitude) { SRID = SridWgs84 };
    }
}
