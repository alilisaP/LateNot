using LateNot.Schedule.Domain;

namespace LateNot.Schedule.Tests;

public class UserSettingsTests
{
    [Fact]
    public void Stores_default_origin_and_buffer()
    {
        var home = Guid.NewGuid();

        var settings = new UserSettings(home, 7);

        Assert.Equal(home, settings.DefaultOriginPlaceId);
        Assert.Equal(7, settings.BufferMinutes);
    }

    [Fact]
    public void Origin_can_be_cleared()
    {
        var settings = new UserSettings(Guid.NewGuid(), 5);

        settings.SetDefaultOrigin(null);

        Assert.Null(settings.DefaultOriginPlaceId);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(UserSettings.MaxBufferMinutes)]
    public void Accepts_buffer_within_bounds(int minutes)
        => Assert.Equal(minutes, new UserSettings(null, minutes).BufferMinutes);

    [Theory]
    [InlineData(-1)]
    [InlineData(UserSettings.MaxBufferMinutes + 1)]
    public void Rejects_buffer_out_of_bounds(int minutes)
        => Assert.Throws<ArgumentOutOfRangeException>(() => new UserSettings(null, minutes));
}
