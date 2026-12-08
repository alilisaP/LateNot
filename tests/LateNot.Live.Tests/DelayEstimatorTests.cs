using LateNot.Live.Domain;
using NodaTime;

namespace LateNot.Live.Tests;

public class DelayEstimatorTests
{
    // 2026-12-08 in Warsaw: the service day starts at local midnight = 23:00 UTC the day before.
    private static readonly DateTimeZone Warsaw = DateTimeZoneProviders.Tzdb["Europe/Warsaw"];
    private static readonly LocalDate Day = new(2026, 12, 8);
    private static readonly Instant DayStart = GtfsTime.ServiceDayStart(Day, Warsaw);

    private static Instant At(int hour, int minute, int second = 0) => DayStart + Duration.FromSeconds(hour * 3600 + minute * 60 + second);

    /// <summary>Stops on one meridian; 0.01 degrees of latitude is about 1.1 km. Each tuple is (latitude, time of day in seconds).</summary>
    private static ScheduledTrip Trip(params (double Lat, int Seconds)[] stops)
    {
        var table = new StopTable(
            stops.Select((_, i) => $"s{i}").ToArray(),
            stops.Select(s => s.Lat).ToArray(),
            stops.Select(_ => 21.0).ToArray());
        return new ScheduledTrip("2026-12-08:17:PcS:1:1000", "17", Day, DayStart, table,
            stops.Select((s, i) => new StopTime(i, s.Seconds, s.Seconds)).ToArray());
    }

    private static readonly int Ten = 10 * 3600;

    // Stops 1.1 km apart, three minutes between them.
    private static ScheduledTrip Line() => Trip((52.20, Ten), (52.21, Ten + 180), (52.22, Ten + 360));

    [Fact]
    public void On_time_in_the_middle_of_a_segment_is_no_delay()
    {
        var estimate = DelayEstimator.Estimate(Line(), At(10, 1, 30), 52.205, 21.0)!;

        Assert.Equal(Duration.Zero, estimate.Delay);
        Assert.Equal(0, estimate.SegmentIndex);
        Assert.Equal(0.5, estimate.Fraction, 2);
        Assert.True(estimate.OffRouteMeters < 1);
    }

    [Theory]
    [InlineData(10, 3, 30, 120)]   // two minutes late
    [InlineData(10, 0, 30, -60)]   // a minute early
    [InlineData(10, 1, 30, 0)]
    public void Delay_is_report_time_minus_scheduled_time_at_that_place(int h, int m, int s, int expectedSeconds)
    {
        var estimate = DelayEstimator.Estimate(Line(), At(h, m, s), 52.205, 21.0)!;
        Assert.Equal(Duration.FromSeconds(expectedSeconds), estimate.Delay);
    }

    [Fact]
    public void Works_in_a_later_segment()
    {
        // Halfway between the second and third stop, scheduled for 10:04:30; reported at 10:06:30.
        var estimate = DelayEstimator.Estimate(Line(), At(10, 6, 30), 52.215, 21.0)!;

        Assert.Equal(1, estimate.SegmentIndex);
        Assert.Equal(Duration.FromMinutes(2), estimate.Delay);
    }

    [Theory]
    [InlineData(9, 55)]   // five minutes before departure
    [InlineData(8, 0)]    // two hours before: buses lay over at the terminus for a long time
    [InlineData(10, 0)]   // exactly at the departure time
    public void A_vehicle_waiting_at_the_first_stop_before_departure_has_not_started_and_is_not_early(int hour, int minute)
    {
        var estimate = DelayEstimator.Estimate(Line(), At(hour, minute), 52.20, 21.0)!;

        Assert.True(estimate.NotStarted);
        Assert.Equal(Duration.Zero, estimate.Delay);
    }

    [Fact]
    public void A_vehicle_that_has_not_left_the_first_stop_after_its_departure_time_is_late()
    {
        var estimate = DelayEstimator.Estimate(Line(), At(10, 2), 52.20, 21.0)!;

        Assert.False(estimate.NotStarted);
        Assert.Equal(Duration.FromMinutes(2), estimate.Delay);
    }

    [Fact]
    public void A_vehicle_well_away_from_the_first_stop_before_departure_is_judged_normally()
    {
        // 550 m up the road at 09:59:00: it is running a minute early, not waiting.
        var estimate = DelayEstimator.Estimate(Line(), At(9, 59), 52.205, 21.0)!;

        Assert.False(estimate.NotStarted);
        Assert.Equal(Duration.FromSeconds(-150), estimate.Delay);
    }

    [Fact]
    public void A_vehicle_at_the_last_stop_a_little_late_is_late()
    {
        var estimate = DelayEstimator.Estimate(Line(), At(10, 8), 52.22, 21.0)!;

        Assert.Equal(Duration.FromMinutes(2), estimate.Delay);
        Assert.Equal(1, estimate.Fraction);
    }

    [Fact]
    public void A_vehicle_far_from_the_route_has_no_estimate()
    {
        // About 1.4 km east of the line.
        Assert.Null(DelayEstimator.Estimate(Line(), At(10, 1, 30), 52.205, 21.02));
    }

    [Fact]
    public void A_vehicle_slightly_off_the_line_still_counts()
    {
        // 0.001 degrees of longitude is about 68 m at this latitude.
        var estimate = DelayEstimator.Estimate(Line(), At(10, 1, 30), 52.205, 21.001)!;
        Assert.InRange(estimate.OffRouteMeters, 60, 75);
    }

    [Fact]
    public void A_report_hours_away_from_the_schedule_has_no_estimate()
    {
        Assert.Null(DelayEstimator.Estimate(Line(), At(13, 0), 52.205, 21.0));
        Assert.Null(DelayEstimator.Estimate(Line(), At(10, 30), 52.22, 21.0)); // more than 20 min after the last arrival
    }

    [Fact]
    public void A_route_that_passes_the_same_place_twice_is_told_apart_by_time()
    {
        // Out to 52.21 and back to where it started: the way back is at 10:05-10:10.
        var loop = Trip((52.20, Ten), (52.21, Ten + 300), (52.20, Ten + 600));

        var way_back = DelayEstimator.Estimate(loop, At(10, 7, 30), 52.205, 21.0)!;
        var way_out = DelayEstimator.Estimate(loop, At(10, 2, 30), 52.205, 21.0)!;

        Assert.Equal(1, way_back.SegmentIndex);
        Assert.Equal(Duration.Zero, way_back.Delay);
        Assert.Equal(0, way_out.SegmentIndex);
        Assert.Equal(Duration.Zero, way_out.Delay);
    }

    [Fact]
    public void Trips_with_fewer_than_two_stops_have_no_estimate()
        => Assert.Null(DelayEstimator.Estimate(Trip((52.20, Ten)), At(10, 0), 52.20, 21.0));

    [Fact]
    public void Two_stops_at_the_same_place_do_not_divide_by_zero()
    {
        var estimate = DelayEstimator.Estimate(Trip((52.20, Ten), (52.20, Ten + 60)), At(10, 0, 30), 52.20, 21.0)!;
        Assert.Equal(0, estimate.Fraction);
    }

    [Fact]
    public void Takes_the_position_and_time_from_a_vehicle_report()
    {
        var vehicle = new VehiclePosition("v", "2026-12-08:17:PcS:1:1000", null, null, 52.205, 21.0, At(10, 3, 30));
        Assert.Equal(Duration.FromMinutes(2), DelayEstimator.Estimate(Line(), vehicle)!.Delay);
    }
}

public class GtfsTimeAndTripIdTests
{
    private static readonly DateTimeZone Warsaw = DateTimeZoneProviders.Tzdb["Europe/Warsaw"];

    [Theory]
    [InlineData("00:00:00", 0)]
    [InlineData("08:05:09", 29109)]
    [InlineData("25:10:00", 90600)]   // after midnight, still the previous service day
    [InlineData(" 7:30:00 ", 27000)]
    public void Parses_times(string text, int seconds) => Assert.Equal(seconds, GtfsTime.ParseSeconds(text));

    [Theory]
    [InlineData("")]
    [InlineData("12:00")]
    [InlineData("aa:bb:cc")]
    [InlineData("10:61:00")]
    [InlineData("-1:00:00")]
    public void Rejects_bad_times(string text) => Assert.Null(GtfsTime.ParseSeconds(text));

    [Fact]
    public void The_service_day_starts_at_midnight_on_an_ordinary_day()
        => Assert.Equal(Instant.FromUtc(2026, 12, 7, 23, 0), GtfsTime.ServiceDayStart(new LocalDate(2026, 12, 8), Warsaw));

    [Fact]
    public void The_service_day_starts_at_one_in_the_morning_on_the_day_the_clocks_go_back()
        // 2026-10-25: noon is 11:00 UTC (CET), minus 12 hours = 23:00 UTC the day before = 01:00 local (CEST).
        => Assert.Equal(Instant.FromUtc(2026, 10, 24, 23, 0), GtfsTime.ServiceDayStart(new LocalDate(2026, 10, 25), Warsaw));

    [Fact]
    public void The_service_day_starts_at_23_the_evening_before_on_the_day_the_clocks_go_forward()
        // 2026-03-29: noon is 10:00 UTC (CEST), minus 12 hours = 22:00 UTC the day before = 23:00 local (CET).
        => Assert.Equal(Instant.FromUtc(2026, 3, 28, 22, 0), GtfsTime.ServiceDayStart(new LocalDate(2026, 3, 29), Warsaw));

    [Fact]
    public void Parses_a_trip_id()
    {
        var id = TripId.Parse("2026-12-08:15:PcS:3:1919")!;

        Assert.Equal(new LocalDate(2026, 12, 8), id.ServiceDate);
        Assert.Equal("15", id.Route);
        Assert.Equal("2026-12-08:15:PcS:3:1919", id.Full);
    }

    [Fact]
    public void Drops_a_feed_prefix_in_front_of_the_trip_id()
        => Assert.Equal("2026-12-08:L-5:PcS:685:1939", TripId.Parse("1:2026-12-08:L-5:PcS:685:1939")!.Full);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("M1_2026")]
    [InlineData("2026-13-45:15:PcS:3:1919")]
    [InlineData("2026-12-08:")]
    public void Other_text_is_not_a_trip_id(string? text) => Assert.Null(TripId.Parse(text));
}
