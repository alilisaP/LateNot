using LateNot.Schedule.Domain;

namespace LateNot.Schedule.Features;

/// <param name="EventCount">How many events happen here; only the place list fills it in. A place with events cannot be deleted.</param>
public sealed record PlaceResponse(Guid Id, string Name, double Latitude, double Longitude, string? Address, int EventCount = 0)
{
    internal static PlaceResponse From(Place p) => new(p.Id, p.Name, p.Location.Y, p.Location.X, p.Address);
}
