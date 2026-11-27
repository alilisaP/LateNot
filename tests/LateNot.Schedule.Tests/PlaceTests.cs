using LateNot.Schedule.Domain;

namespace LateNot.Schedule.Tests;

public class PlaceTests
{
    [Fact]
    public void Stores_longitude_as_x_and_latitude_as_y_in_wgs84()
    {
        var place = new Place("PJATK", latitude: 52.2220, longitude: 21.0070);

        Assert.Equal(21.0070, place.Location.X);
        Assert.Equal(52.2220, place.Location.Y);
        Assert.Equal(Place.SridWgs84, place.Location.SRID);
    }

    [Theory]
    [InlineData(91, 0)]
    [InlineData(-91, 0)]
    [InlineData(0, 181)]
    [InlineData(0, -181)]
    public void Rejects_out_of_range_coordinates(double lat, double lon)
        => Assert.Throws<ArgumentOutOfRangeException>(() => new Place("x", lat, lon));

    [Fact]
    public void Rejects_blank_name()
        => Assert.Throws<ArgumentException>(() => new Place(" ", 52, 21));
}
