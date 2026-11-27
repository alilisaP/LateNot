using LateNot.Schedule.Domain;

namespace LateNot.Schedule.Features;

public sealed record PlaceResponse(Guid Id, string Name, double Latitude, double Longitude, string? Address)
{
    internal static PlaceResponse From(Place p) => new(p.Id, p.Name, p.Location.Y, p.Location.X, p.Address);
}
