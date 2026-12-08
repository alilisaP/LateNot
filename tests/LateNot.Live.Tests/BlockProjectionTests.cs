using LateNot.Live.Domain;
using LateNot.Live.Features.Polling;
using LateNot.Live.Features.Trips;
using LateNot.Live.Infrastructure.Gtfs;
using NodaTime;

namespace LateNot.Live.Tests;

public class BlockDelayProjectorTests
{
    private static readonly DateTimeZone Warsaw = DateTimeZoneProviders.Tzdb["Europe/Warsaw"];
    private static readonly LocalDate Day = new(2026, 12, 8);
    private static readonly Instant DayStart = GtfsTime.ServiceDayStart(Day, Warsaw);

    private static Instant At(int h, int m) => DayStart + Duration.FromSeconds(h * 3600 + m * 60);

    /// <summary>A trip from 'dep' to 'arr' (minutes after midnight on the service day).</summary>
    private static ScheduledTrip Trip(string name, int depMinute, int arrMinute)
    {
        var stops = new StopTable(["a", "b"], [52.2, 52.21], [21.0, 21.0]);
        return new ScheduledTrip($"2026-12-08:17:PcS:1:{name}", "17", Day, DayStart, stops,
            [new StopTime(0, depMinute * 60, depMinute * 60), new StopTime(1, arrMinute * 60, arrMinute * 60)]);
    }

    // 10:00-10:06, then 10:12-10:18 (6 min layover), 10:20-10:26 (2 min), 10:26-10:30 (none), 12:00-12:10, 15:00-15:10
    private static readonly IReadOnlyList<ScheduledTrip> Block =
    [
        Trip("t0", 600, 606), Trip("t1", 612, 618), Trip("t2", 620, 626), Trip("t3", 626, 630), Trip("t4", 720, 730), Trip("t5", 900, 910),
    ];

    private static Duration? Project(int from, int to, int delaySeconds, int reportedAtMinutes = 9 * 60 + 55) =>
        BlockDelayProjector.Project(Block, from, to, Duration.FromSeconds(delaySeconds), At(reportedAtMinutes / 60, reportedAtMinutes % 60));

    [Fact]
    public void The_layover_between_trips_absorbs_part_of_the_delay()
        => Assert.Equal(Duration.FromSeconds(140), Project(0, 1, 500));   // 500 s late, 360 s layover

    [Fact]
    public void Every_trip_change_on_the_way_absorbs_its_layover()
        => Assert.Equal(Duration.FromSeconds(20), Project(0, 2, 500));    // 500 - 360 - 120

    [Fact]
    public void Without_a_layover_the_whole_delay_carries_over()
        => Assert.Equal(Duration.FromSeconds(300), Project(2, 3, 300));

    [Fact]
    public void A_delay_smaller_than_the_layover_is_gone_by_the_next_trip()
        => Assert.Equal(Duration.Zero, Project(0, 1, 200));

    [Fact]
    public void An_early_vehicle_waits_so_the_next_trip_is_on_time()
        => Assert.Equal(Duration.Zero, Project(0, 1, -90));

    [Fact]
    public void A_zero_delay_stays_zero()
        => Assert.Equal(Duration.Zero, Project(2, 3, 0));

    [Theory]
    [InlineData(1, 1)]   // the trip it is already on
    [InlineData(2, 1)]   // an earlier trip
    [InlineData(0, 9)]   // beyond the block
    [InlineData(-1, 1)]  // the vehicle's trip is not in the block
    public void Only_a_later_trip_in_the_block_can_be_projected(int from, int to)
        => Assert.Null(Project(from, to, 300));

    [Fact]
    public void Too_far_ahead_the_current_delay_says_nothing()
    {
        Assert.NotNull(Project(0, 4, 300, reportedAtMinutes: 10 * 60));   // departs 12:00, report 10:00: exactly two hours, still counted
        Assert.Null(Project(0, 4, 300));                                  // report 09:55: two hours five minutes
        Assert.Null(Project(0, 5, 300));                                  // 15:00 is five hours ahead
    }

    [Fact]
    public void The_horizon_is_measured_from_the_report()
        => Assert.NotNull(Project(0, 5, 300, reportedAtMinutes: 14 * 60 + 30));
}

public class BlockIndexTests
{
    private static MemoryStream ZipWithBlock()
    {
        var extra = """
            2026-12-08:17:PcS:1:1200,0,A,10:20:00,10:20:00,0
            2026-12-08:17:PcS:1:1200,1,C,10:26:00,10:26:00,0
            2026-12-08:17:PcS:1:0900,0,A,09:00:00,09:00:00,0
            2026-12-08:17:PcS:1:0900,1,C,09:06:00,09:06:00,0
            2026-12-08:17:PcS:2:1300,0,A,10:30:00,10:30:00,0
            2026-12-08:17:PcS:2:1300,1,C,10:36:00,10:36:00,0
            """;
        return GtfsScheduleLoaderTests.Zip(stopTimes: GtfsScheduleLoaderTests.StopTimes.TrimEnd() + "\n" + extra + "\n");
    }

    [Fact]
    public void A_block_is_the_trip_id_without_its_start_time()
    {
        Assert.Equal("2026-12-08:15:PcS:3", TripId.Parse("2026-12-08:15:PcS:3:1919")!.BlockKey);
        Assert.Equal("2026-12-08:L-5:PcS:685", TripId.Parse("1:2026-12-08:L-5:PcS:685:1939")!.BlockKey); // an OTP prefix is dropped
    }

    [Fact]
    public void The_trips_of_a_block_are_listed_in_order_of_departure()
    {
        var index = GtfsScheduleLoaderTests.LoadToday(ZipWithBlock());

        var block = index.Block("2026-12-08:17:PcS:1");

        Assert.Equal(["2026-12-08:17:PcS:1:0900", "2026-12-08:17:PcS:1:1000", "2026-12-08:17:PcS:1:1200"], block.Select(t => t.TripId));
    }

    [Fact]
    public void Other_blocks_and_unknown_keys_are_kept_apart()
    {
        var index = GtfsScheduleLoaderTests.LoadToday(ZipWithBlock());

        Assert.Equal(["2026-12-08:17:PcS:2:1300"], index.Block("2026-12-08:17:PcS:2").Select(t => t.TripId));
        Assert.Empty(index.Block("2026-12-08:17:PcS:99"));
        Assert.Empty(ScheduleIndex.Empty.Block("anything"));
    }

    [Fact]
    public void A_trip_knows_its_block()
        => Assert.Equal("2026-12-08:17:PcS:1", GtfsScheduleLoaderTests.LoadToday().Find("2026-12-08:17:PcS:1:1000")!.BlockKey);
}

public class TripProjectionTests
{
    // 10:10 Warsaw. The vehicle V/17/1 runs trips 1000 (10:00-10:06), 1100 (10:12-10:18), 1200 (10:20-10:26) and 1500 (11:00-11:06),
    // then 1900 (14:00-14:06). Trip 2 is another vehicle's.
    private static readonly Instant Now = Instant.FromUtc(2026, 12, 8, 9, 10);

    private const string T1000 = "2026-12-08:17:PcS:1:1000";
    private const string T1100 = "2026-12-08:17:PcS:1:1100";
    private const string T1200 = "2026-12-08:17:PcS:1:1200";
    private const string T1500 = "2026-12-08:17:PcS:1:1500";
    private const string T1900 = "2026-12-08:17:PcS:1:1900";
    private const string Other = "2026-12-08:17:PcS:2:1300";

    private static string Rows(string trip, string a, string b, string c) =>
        $"{trip},0,A,{a},{a},0\n{trip},1,B,{b},{b},0\n{trip},2,C,{c},{c},0\n";

    private readonly LiveState _state = new();
    private readonly ScheduleIndexHolder _holder = new();
    private readonly TripTracker _tracker;

    public TripProjectionTests()
    {
        _tracker = new TripTracker(_state, _holder, new FixedClock(Now));
        var times = "trip_id,stop_sequence,stop_id,arrival_time,departure_time,pickup_type\n"
            + Rows(T1000, "10:00:00", "10:03:00", "10:06:00") + Rows(T1100, "10:12:00", "10:15:00", "10:18:00")
            + Rows(T1200, "10:20:00", "10:23:00", "10:26:00") + Rows(T1500, "11:00:00", "11:03:00", "11:06:00")
            + Rows(T1900, "14:00:00", "14:03:00", "14:06:00") + Rows(Other, "10:30:00", "10:33:00", "10:36:00");
        _holder.Set(GtfsScheduleLoaderTests.LoadToday(GtfsScheduleLoaderTests.Zip(stopTimes: times)), DateTime.UtcNow, []);
    }

    private void Vehicle(string trip, double lat, int secondsBeforeNow = 10, string id = "V/17/1") =>
        _state.SetPositions(new PositionsView(Now, Now, [new VehiclePosition(id, trip, null, null, lat, 21.0, Now - Duration.FromSeconds(secondsBeforeNow))], null), Now);

    /// <summary>On trip 1000, halfway between A and B (scheduled 10:01:30), reported at 10:09:50: 500 s late.</summary>
    private void LateOnFirstTrip() => Vehicle(T1000, 52.225);

    [Fact]
    public void The_next_trip_of_a_late_vehicle_is_projected_less_the_layover()
    {
        LateOnFirstTrip();

        var info = _tracker.Find(T1100)!;

        Assert.Equal(DelayState.Projected, info.State);
        Assert.Equal(Duration.FromSeconds(140), info.Delay);   // 500 s late, 6 min layover
        Assert.Equal("V/17/1", info.Vehicle.VehicleId);
        Assert.Equal(T1000, info.Vehicle.TripId);              // the vehicle is still on the earlier trip
        Assert.Equal(T1100, info.TripId);
        Assert.Equal(Duration.FromSeconds(10), info.ReportAge);
    }

    [Fact]
    public void A_trip_two_changes_ahead_gets_what_is_left_after_both_layovers()
    {
        LateOnFirstTrip();
        Assert.Equal(Duration.FromSeconds(20), _tracker.Find(T1200)!.Delay);   // 500 - 360 - 120
    }

    [Fact]
    public void A_later_trip_after_a_long_layover_is_on_time()
    {
        LateOnFirstTrip();
        Assert.Equal(Duration.Zero, _tracker.Find(T1500)!.Delay);
    }

    [Fact]
    public void A_vehicle_that_is_early_projects_no_delay()
    {
        Vehicle(T1000, 52.225, secondsBeforeNow: 540); // reported 10:01:00: 30 s early
        Assert.Equal(Duration.Zero, _tracker.Find(T1100)!.Delay);
    }

    [Fact]
    public void A_vehicle_waiting_at_the_terminus_of_its_current_trip_projects_no_delay()
    {
        Vehicle(T1000, 52.22, secondsBeforeNow: 900); // at stop A at 09:55, before its 10:00 departure
        var info = _tracker.Find(T1100)!;

        Assert.Equal(DelayState.Projected, info.State);
        Assert.Equal(Duration.Zero, info.Delay);
    }

    [Fact]
    public void A_trip_that_has_its_own_vehicle_is_never_projected()
    {
        Vehicle(T1100, 52.22, secondsBeforeNow: 5); // already assigned its next trip, waiting at stop A

        Assert.Equal(DelayState.NotStarted, _tracker.Find(T1100)!.State);
    }

    [Fact]
    public void A_vehicle_further_along_than_the_asked_trip_says_nothing_about_it()
    {
        Vehicle(T1200, 52.225, secondsBeforeNow: 5);
        Assert.Null(_tracker.Find(T1100)); // that trip is already over
    }

    [Fact]
    public void Another_vehicles_trip_is_not_projected_from_this_one()
    {
        LateOnFirstTrip();
        Assert.Null(_tracker.Find(Other));
    }

    [Fact]
    public void Too_far_ahead_there_is_no_projection()
    {
        LateOnFirstTrip();
        Assert.Null(_tracker.Find(T1900)); // 14:00: nearly four hours after the report
    }

    [Fact]
    public void A_vehicle_off_its_route_gives_no_basis_for_a_projection()
    {
        Vehicle(T1000, 52.30);
        Assert.Null(_tracker.Find(T1100));
    }

    [Fact]
    public void Without_a_loaded_timetable_there_is_nothing_to_project_from()
    {
        var tracker = new TripTracker(_state, new ScheduleIndexHolder(), new FixedClock(Now));
        LateOnFirstTrip();

        Assert.Null(tracker.Find(T1100));
    }

    [Fact]
    public void A_trip_that_is_not_in_the_timetable_is_not_found()
    {
        LateOnFirstTrip();
        Assert.Null(_tracker.Find("2026-12-08:17:PcS:1:1777"));
    }

    [Fact]
    public void The_live_delays_contract_reports_the_projected_delay()
    {
        LateOnFirstTrip();

        var delay = new LiveDelays(_tracker).GetDelay("1:" + T1100)!; // OTP's prefixed id

        Assert.Equal(Duration.FromSeconds(140), delay.Delay);
        Assert.False(delay.NotStarted);
        Assert.Equal(Duration.FromSeconds(10), delay.ReportAge);
    }

    private sealed class FixedClock(Instant now) : IClock
    {
        public Instant GetCurrentInstant() => now;
    }
}
