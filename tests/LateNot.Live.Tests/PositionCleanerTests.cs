using LateNot.Live.Domain;
using NodaTime;

namespace LateNot.Live.Tests;

public class PositionCleanerTests
{
    private static readonly Instant T0 = Instant.FromUtc(2026, 12, 8, 12, 0);

    // About 1 km north of the Palace of Culture (52.2318, 21.0060): 0.009 degrees of latitude ≈ 1 km.
    private const double Lat = 52.2318, Lon = 21.0060, KmInLat = 0.009;

    private static VehiclePosition Pos(string id, int secondsAfterT0, double lat = Lat, double lon = Lon) =>
        new(id, "trip", null, null, lat, lon, T0 + Duration.FromSeconds(secondsAfterT0));

    private static PositionsSnapshot Snapshot(int feedSecondsAfterT0, params VehiclePosition[] positions) =>
        new(T0 + Duration.FromSeconds(feedSecondsAfterT0), positions);

    private static int Count(CleanedPositions result, RejectReason reason) => result.Report.Rejected.GetValueOrDefault(reason);

    [Fact]
    public void Accepts_a_fresh_position()
    {
        var result = new PositionCleaner().Clean(Snapshot(10, Pos("v1", 5)));

        Assert.Equal("v1", Assert.Single(result.Positions).VehicleId);
        Assert.Equal(1, result.Report.Received);
        Assert.Equal(1, result.Report.Accepted);
        Assert.Equal(0, result.Report.RejectedTotal);
    }

    [Fact]
    public void Rejects_stale_positions_but_keeps_the_boundary()
    {
        var result = new PositionCleaner().Clean(Snapshot(200,
            Pos("old", 79),    // 121 s old
            Pos("edge", 80))); // exactly 120 s old

        Assert.Equal("edge", Assert.Single(result.Positions).VehicleId);
        Assert.Equal(1, Count(result, RejectReason.Stale));
    }

    [Fact]
    public void Rejects_positions_from_the_future_but_tolerates_small_skew()
    {
        var result = new PositionCleaner().Clean(Snapshot(10,
            Pos("skewed", 40),     // 30 s ahead of the feed: fine
            Pos("future", 41)));   // 31 s ahead

        Assert.Equal("skewed", Assert.Single(result.Positions).VehicleId);
        Assert.Equal(1, Count(result, RejectReason.FromTheFuture));
    }

    [Theory]
    [InlineData(0, 0)]            // no-fix placeholder
    [InlineData(48.85, 2.35)]     // Paris
    [InlineData(52.2318, 25.0)]   // right latitude, wrong longitude
    public void Rejects_positions_outside_the_area(double lat, double lon)
    {
        var result = new PositionCleaner().Clean(Snapshot(10, Pos("v1", 5, lat, lon)));

        Assert.Empty(result.Positions);
        Assert.Equal(1, Count(result, RejectReason.OutOfBounds));
    }

    [Fact]
    public void Keeps_only_the_newest_of_duplicates_within_a_snapshot()
    {
        var result = new PositionCleaner().Clean(Snapshot(20,
            Pos("v1", 5, Lat, Lon),
            Pos("v1", 15, Lat + 0.001, Lon),
            Pos("v1", 10, Lat + 0.0005, Lon)));

        var kept = Assert.Single(result.Positions);
        Assert.Equal(T0 + Duration.FromSeconds(15), kept.Timestamp);
        Assert.Equal(2, Count(result, RejectReason.Duplicate));
        Assert.Equal(3, result.Report.Received);
    }

    [Fact]
    public void Rejects_a_repeat_of_the_last_timestamp_and_an_older_one()
    {
        var cleaner = new PositionCleaner();
        cleaner.Clean(Snapshot(20, Pos("v1", 15)));

        var repeat = cleaner.Clean(Snapshot(25, Pos("v1", 15)));
        var older = cleaner.Clean(Snapshot(30, Pos("v1", 10)));

        Assert.Empty(repeat.Positions);
        Assert.Equal(1, Count(repeat, RejectReason.Duplicate));
        Assert.Empty(older.Positions);
        Assert.Equal(1, Count(older, RejectReason.OlderThanKnown));
    }

    [Fact]
    public void Accepts_normal_movement()
    {
        var cleaner = new PositionCleaner();
        cleaner.Clean(Snapshot(10, Pos("v1", 0)));

        // 1 km in 100 s = 10 m/s (36 km/h).
        var result = cleaner.Clean(Snapshot(110, Pos("v1", 100, Lat + KmInLat, Lon)));

        Assert.Single(result.Positions);
    }

    [Fact]
    public void Rejects_a_gps_jump_and_recovers_when_the_vehicle_is_back_on_its_track()
    {
        var cleaner = new PositionCleaner();
        cleaner.Clean(Snapshot(10, Pos("v1", 0)));

        // 1 km in 10 s = 100 m/s: impossible.
        var glitch = cleaner.Clean(Snapshot(20, Pos("v1", 10, Lat + KmInLat, Lon)));
        // The next fix is near the last accepted one again.
        var back = cleaner.Clean(Snapshot(30, Pos("v1", 20, Lat + 0.0001, Lon)));

        Assert.Empty(glitch.Positions);
        Assert.Equal(1, Count(glitch, RejectReason.Jump));
        Assert.Single(back.Positions);
        Assert.Equal(Lat + 0.0001, cleaner.Latest.Single().Latitude, 6);
    }

    [Fact]
    public void Believes_a_new_location_after_repeated_jumps()
    {
        var cleaner = new PositionCleaner(new CleaningOptions { JumpsBeforeReset = 3 });
        cleaner.Clean(Snapshot(10, Pos("v1", 0)));

        var far = Lat + 10 * KmInLat;
        var first = cleaner.Clean(Snapshot(20, Pos("v1", 10, far, Lon)));
        var second = cleaner.Clean(Snapshot(30, Pos("v1", 20, far, Lon)));
        var third = cleaner.Clean(Snapshot(40, Pos("v1", 30, far, Lon)));

        Assert.Empty(first.Positions);
        Assert.Empty(second.Positions);
        Assert.Single(third.Positions);
        Assert.Equal(far, cleaner.Latest.Single().Latitude, 6);
    }

    [Fact]
    public void A_long_silence_makes_the_distance_plausible()
    {
        var cleaner = new PositionCleaner();
        cleaner.Clean(Snapshot(10, Pos("v1", 0)));

        // 10 km after 10 minutes = ~17 m/s, but the vehicle is forgotten after 10 minutes anyway; either way it is accepted.
        var result = cleaner.Clean(Snapshot(600, Pos("v1", 590, Lat + 10 * KmInLat, Lon)));

        Assert.Single(result.Positions);
    }

    [Fact]
    public void Forgets_vehicles_that_went_quiet()
    {
        var cleaner = new PositionCleaner();
        cleaner.Clean(Snapshot(10, Pos("gone", 0), Pos("stays", 0)));
        Assert.Equal(2, cleaner.TrackedVehicles);

        cleaner.Clean(Snapshot(700, Pos("stays", 695)));

        Assert.Equal(["stays"], cleaner.Latest.Select(p => p.VehicleId));
    }

    [Fact]
    public void Vehicles_are_judged_independently()
    {
        var cleaner = new PositionCleaner();
        cleaner.Clean(Snapshot(10, Pos("a", 0), Pos("b", 0, Lat + 0.1, Lon)));

        var result = cleaner.Clean(Snapshot(20,
            Pos("a", 10, Lat + KmInLat, Lon),          // jump for a
            Pos("b", 10, Lat + 0.1 + 0.0001, Lon)));   // fine for b

        Assert.Equal(["b"], result.Positions.Select(p => p.VehicleId));
        Assert.Equal(1, Count(result, RejectReason.Jump));
    }

    [Fact]
    public void Cleans_the_real_snapshot_without_losing_most_vehicles()
    {
        var snapshot = LateNot.Live.Infrastructure.Feeds.GtfsRealtimeParser.ParsePositions(
            File.ReadAllBytes(Path.Combine("Fixtures", "vehicles.pb")));

        var result = new PositionCleaner().Clean(snapshot);

        Assert.True(result.Report.Accepted > snapshot.Positions.Count * 0.95,
            $"accepted {result.Report.Accepted} of {snapshot.Positions.Count}");
        Assert.Equal(result.Report.Received, result.Report.Accepted + result.Report.RejectedTotal);
    }

    [Fact]
    public void Nine_millidegrees_of_latitude_is_about_a_kilometre()
    {
        Assert.InRange(GeoMath.DistanceMeters(Lat, Lon, Lat + KmInLat, Lon), 995, 1005);
        Assert.Equal(0, GeoMath.DistanceMeters(Lat, Lon, Lat, Lon));
    }
}
