using System.IO.Compression;
using System.Text;
using LateNot.Live.Domain;
using LateNot.Live.Features.Polling;
using LateNot.Live.Features.Trips;
using LateNot.Live.Infrastructure.Gtfs;
using NodaTime;

namespace LateNot.Live.Tests;

public class GtfsScheduleLoaderTests
{
    private static readonly DateTimeZone Warsaw = DateTimeZoneProviders.Tzdb["Europe/Warsaw"];
    private static readonly LocalDate Today = new(2026, 12, 8);
    private static readonly Instant Now = Instant.FromUtc(2026, 12, 8, 10, 0);

    internal const string Stops = """
        stop_id,stop_name,stop_code,stop_lat,stop_lon
        A,"Plac Zbawiciela, 01",01,52.2200,21.0000
        B,Middle,02,52.2300,21.0000
        C,End,03,52.2400,21.0000
        NOCOORDS,Station,04,,
        """;

    internal const string StopTimes = """
        trip_id,stop_sequence,stop_id,arrival_time,departure_time,pickup_type
        2026-12-08:17:PcS:1:1000,2,C,10:06:00,10:06:00,0
        2026-12-08:17:PcS:1:1000,0,A,10:00:00,10:00:00,0
        2026-12-08:17:PcS:1:1000,1,B,10:03:00,10:03:30,0
        2026-12-07:N1:PcS:2:2000,0,A,24:10:00,24:10:00,0
        2026-12-07:N1:PcS:2:2000,1,B,24:20:00,24:20:00,0
        2026-12-15:17:PcS:1:1000,0,A,10:00:00,10:00:00,0
        2026-12-15:17:PcS:1:1000,1,B,10:03:00,10:03:00,0
        2026-12-08:99:PcS:3:3000,0,A,11:00:00,11:00:00,0
        2026-12-08:99:PcS:3:3000,1,UNKNOWN,11:05:00,11:05:00,0
        2026-12-08:99:PcS:3:3000,2,B,,,0
        2026-12-08:88:PcS:4:4000,0,A,12:00:00,12:00:00,0
        """;

    internal static MemoryStream Zip(string stops = Stops, string stopTimes = StopTimes)
    {
        var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in new[] { ("stops.txt", stops), ("stop_times.txt", stopTimes) })
            {
                using var writer = new StreamWriter(archive.CreateEntry(name).Open(), new UTF8Encoding(false));
                writer.Write(content.ReplaceLineEndings("\n"));
            }
        }
        buffer.Position = 0;
        return buffer;
    }

    internal static ScheduleIndex LoadToday(MemoryStream? zip = null) =>
        GtfsScheduleLoader.Load(zip ?? Zip(), [Today.PlusDays(-1), Today], Warsaw, Now);

    [Fact]
    public void Loads_the_trips_of_the_wanted_days_only()
    {
        var index = LoadToday();

        Assert.NotNull(index.Find("2026-12-08:17:PcS:1:1000"));
        Assert.NotNull(index.Find("2026-12-07:N1:PcS:2:2000"));
        Assert.Null(index.Find("2026-12-15:17:PcS:1:1000")); // not a wanted day
        Assert.Equal([new LocalDate(2026, 12, 7), Today], index.Dates);
        Assert.Equal(Now, index.LoadedAt);
    }

    [Fact]
    public void Orders_stops_by_sequence_and_reads_times_and_positions()
    {
        var trip = LoadToday().Find("2026-12-08:17:PcS:1:1000")!;

        Assert.Equal("17", trip.RouteId);
        Assert.Equal(Today, trip.ServiceDate);
        Assert.Equal(3, trip.StopCount);
        Assert.Equal(["A", "B", "C"], Enumerable.Range(0, 3).Select(i => trip.StopAt(i).StopId));

        var middle = trip.StopAt(1);
        Assert.Equal(52.23, middle.Latitude);
        Assert.Equal(Instant.FromUtc(2026, 12, 8, 9, 3, 0), middle.Arrival);     // 10:03 Warsaw = 09:03 UTC
        Assert.Equal(Instant.FromUtc(2026, 12, 8, 9, 3, 30), middle.Departure);
        Assert.Equal(Instant.FromUtc(2026, 12, 8, 9, 0), trip.FirstDeparture);
        Assert.Equal(Instant.FromUtc(2026, 12, 8, 9, 6), trip.LastArrival);
    }

    [Fact]
    public void A_night_trip_runs_past_midnight_under_the_previous_service_date()
    {
        var trip = LoadToday().Find("2026-12-07:N1:PcS:2:2000")!;

        // 24:10 on service day 12-07 is 00:10 on 12-08 in Warsaw = 23:10 UTC on 12-07.
        Assert.Equal(Instant.FromUtc(2026, 12, 7, 23, 10), trip.FirstDeparture);
    }

    [Fact]
    public void Skips_rows_with_unknown_stops_and_missing_times()
    {
        var trip = LoadToday().Find("2026-12-08:99:PcS:3:3000");

        // Of three rows only the first is usable, and a trip needs two stops.
        Assert.Null(trip);
    }

    [Fact]
    public void Drops_trips_with_a_single_stop()
        => Assert.Null(LoadToday().Find("2026-12-08:88:PcS:4:4000"));

    [Fact]
    public void Counts_trips()
        => Assert.Equal(2, LoadToday().TripCount);

    [Fact]
    public void Missing_files_are_a_gtfs_error()
    {
        var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
            archive.CreateEntry("agency.txt");
        buffer.Position = 0;

        Assert.Throws<GtfsException>(() => LoadToday(buffer));
    }

    [Fact]
    public void Missing_columns_are_a_gtfs_error()
        => Assert.Throws<GtfsException>(() => LoadToday(Zip(stops: "stop_id,stop_name\nA,x\n")));

    [Fact]
    public void Quoted_fields_with_commas_and_escaped_quotes_are_split_correctly()
    {
        Assert.Equal(["A", "Plac Zbawiciela, 01", "say \"hi\"", ""], GtfsScheduleLoader.SplitCsv("A,\"Plac Zbawiciela, 01\",\"say \"\"hi\"\"\","));
        Assert.Equal(["a", "b\r".TrimEnd('\r')], GtfsScheduleLoader.SplitCsv("a,b\r"));
    }
}

public class TripTrackerTests
{
    private static readonly Instant Now = Instant.FromUtc(2026, 12, 8, 9, 2); // 10:02 Warsaw
    private const string TripA = "2026-12-08:17:PcS:1:1000";

    private readonly LiveState _state = new();
    private readonly ScheduleIndexHolder _holder = new();
    private readonly TripTracker _tracker;

    public TripTrackerTests()
    {
        _tracker = new TripTracker(_state, _holder, new FixedClock(Now));
    }

    private void LoadSchedule() =>
        _holder.Set(GtfsScheduleLoaderTests.LoadToday(), DateTime.UtcNow, []);

    private void Vehicles(params VehiclePosition[] vehicles) =>
        _state.SetPositions(new PositionsView(Now, Now, vehicles, null), Now);

    private static VehiclePosition Vehicle(string id, string? trip, double lat, int secondsBeforeNow = 10) =>
        new(id, trip, null, null, lat, 21.0, Now - Duration.FromSeconds(secondsBeforeNow));

    [Fact]
    public void Estimates_the_delay_of_a_vehicle_running_the_trip()
    {
        LoadSchedule();
        // Midway between A (10:00:00) and B (arrives 10:03): scheduled 10:01:30. Reported 10:01:50 = 20 s late.
        Vehicles(Vehicle("v1", TripA, 52.225, secondsBeforeNow: 10));

        var info = _tracker.Find(TripA)!;

        Assert.Equal(DelayState.Estimated, info.State);
        Assert.Equal(Duration.FromSeconds(20), info.Delay);
        Assert.Equal("17", info.RouteId);
        Assert.Equal("v1", info.Vehicle.VehicleId);
        Assert.Equal(Duration.FromSeconds(10), info.ReportAge);
    }

    [Fact]
    public void A_vehicle_waiting_at_the_first_stop_has_not_started()
    {
        LoadSchedule();
        // At stop A (departs 10:00 Warsaw = 09:00 UTC); now is 09:02 UTC, so give it a report from 08:50 UTC.
        Vehicles(Vehicle("v1", TripA, 52.2200, secondsBeforeNow: 720));

        var info = _tracker.Find(TripA)!;

        Assert.Equal(DelayState.NotStarted, info.State);
        Assert.Equal(Duration.Zero, info.Delay);
    }

    [Fact]
    public void Finds_a_trip_given_with_a_feed_prefix()
    {
        LoadSchedule();
        Vehicles(Vehicle("v1", TripA, 52.225));

        Assert.NotNull(_tracker.Find("1:" + TripA));
    }

    [Fact]
    public void No_vehicle_means_no_result()
    {
        LoadSchedule();
        Vehicles(Vehicle("v1", "2026-12-08:18:PcS:5:5000", 52.225));

        Assert.Null(_tracker.Find(TripA));
    }

    [Fact]
    public void A_text_that_is_not_a_trip_id_is_not_found()
        => Assert.Null(_tracker.Find("nonsense"));

    [Fact]
    public void Without_a_loaded_timetable_the_vehicle_is_still_reported_but_the_delay_is_unknown()
    {
        Vehicles(Vehicle("v1", TripA, 52.225));

        var info = _tracker.Find(TripA)!;

        Assert.Equal(DelayState.ScheduleUnknown, info.State);
        Assert.Null(info.Delay);
        Assert.Equal("v1", info.Vehicle.VehicleId);
    }

    [Fact]
    public void A_vehicle_far_from_its_route_has_an_unknown_delay()
    {
        LoadSchedule();
        Vehicles(Vehicle("v1", TripA, 52.30)); // 7 km beyond the last stop

        var info = _tracker.Find(TripA)!;

        Assert.Equal(DelayState.OffRoute, info.State);
        Assert.Null(info.Delay);
    }

    [Fact]
    public void When_a_trip_is_reported_twice_the_newer_position_wins()
    {
        LoadSchedule();
        Vehicles(Vehicle("old", TripA, 52.221, secondsBeforeNow: 60), Vehicle("new", TripA, 52.225, secondsBeforeNow: 5));

        Assert.Equal("new", _tracker.Find(TripA)!.Vehicle.VehicleId);
    }

    [Fact]
    public void Sees_new_positions_after_the_next_poll()
    {
        LoadSchedule();
        Vehicles(Vehicle("v1", TripA, 52.225));
        Assert.Equal("v1", _tracker.Find(TripA)!.Vehicle.VehicleId);

        Vehicles(Vehicle("v2", TripA, 52.226));

        Assert.Equal("v2", _tracker.Find(TripA)!.Vehicle.VehicleId);
    }

    [Fact]
    public void Lists_the_vehicles_of_a_line_newest_first_ignoring_case()
    {
        Vehicles(
            Vehicle("a", "2026-12-08:L-5:PcS:1:1", 52.2, secondsBeforeNow: 30),
            Vehicle("b", "2026-12-08:L-5:PcS:2:2", 52.2, secondsBeforeNow: 5),
            Vehicle("c", "2026-12-08:17:PcS:3:3", 52.2),
            Vehicle("d", null, 52.2));

        Assert.Equal(["b", "a"], _tracker.VehiclesOnRoute("l-5").Select(v => v.VehicleId));
    }

    private sealed class FixedClock(Instant now) : IClock
    {
        public Instant GetCurrentInstant() => now;
    }
}

public class ScheduleIndexHolderTests
{
    private static readonly LocalDate Day = new(2026, 12, 8);

    [Fact]
    public void Needs_a_load_until_one_happened()
        => Assert.True(new ScheduleIndexHolder().NeedsReload(DateTime.UtcNow, [Day]));

    [Fact]
    public void Reloads_only_when_the_file_or_the_wanted_days_change()
    {
        var holder = new ScheduleIndexHolder();
        var written = new DateTime(2026, 12, 8, 3, 0, 0, DateTimeKind.Utc);
        holder.Set(ScheduleIndex.Empty, written, [Day]);

        Assert.False(holder.NeedsReload(written, [Day]));
        Assert.True(holder.NeedsReload(written.AddMinutes(1), [Day]));
        Assert.True(holder.NeedsReload(written, [Day.PlusDays(1)]));
    }

    [Fact]
    public void An_error_keeps_the_loaded_timetable()
    {
        var holder = new ScheduleIndexHolder();
        var index = GtfsScheduleLoaderTests.LoadToday();
        holder.Set(index, DateTime.UtcNow, [Day]);

        holder.RecordError("disk on fire");

        Assert.Same(index, holder.Index);
        Assert.Equal("disk on fire", holder.LastError);
        Assert.True(holder.IsLoaded);
    }

    [Fact]
    public void A_successful_load_clears_the_error()
    {
        var holder = new ScheduleIndexHolder();
        holder.RecordError("missing");
        holder.Set(ScheduleIndex.Empty, DateTime.UtcNow, [Day]);
        Assert.Null(holder.LastError);
    }
}

public class GtfsPathResolverTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("latenot-gtfs").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    // GtfsPathResolver is internal to the module and visible to this project.
    private static string? Resolve(string? configured, params string[] starts) =>
        LateNot.Live.Features.Trips.GtfsPathResolver.Resolve(configured, starts);

    [Fact]
    public void Finds_the_otp_file_by_walking_up()
    {
        var zip = Path.Combine(_root, "otp", "data", "warsaw-gtfs.zip");
        Directory.CreateDirectory(Path.GetDirectoryName(zip)!);
        File.WriteAllText(zip, "x");
        var deep = Directory.CreateDirectory(Path.Combine(_root, "backend", "src", "Api")).FullName;

        Assert.Equal(zip, Resolve(null, deep));
    }

    [Fact]
    public void A_configured_path_wins_and_must_exist()
    {
        var file = Path.Combine(_root, "custom.zip");
        File.WriteAllText(file, "x");

        Assert.Equal(file, Resolve(file, _root));
        Assert.Null(Resolve(Path.Combine(_root, "missing.zip"), _root));
    }

    [Fact]
    public void Nothing_found_is_null()
        => Assert.Null(Resolve(null, _root));
}
