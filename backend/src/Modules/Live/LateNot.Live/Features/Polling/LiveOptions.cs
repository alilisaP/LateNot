namespace LateNot.Live.Features.Polling;

public sealed class LiveOptions
{
    public const string SectionName = "Live";

    /// <summary>Set to false to stop polling (the integration tests do, so they never call the real feeds).</summary>
    public bool Enabled { get; set; } = true;

    public string VehiclesUrl { get; set; } = "https://mkuran.pl/gtfs/warsaw/vehicles.pb";
    public string AlertsUrl { get; set; } = "https://mkuran.pl/gtfs/warsaw/alerts.pb";

    /// <summary>Positions change every few seconds; the feed itself is about 12 s behind, so polling faster gains nothing.</summary>
    public int PositionsIntervalSeconds { get; set; } = 15;

    /// <summary>Alerts change rarely.</summary>
    public int AlertsIntervalSeconds { get; set; } = 60;

    /// <summary>
    /// The static GTFS zip the timetables are read from. Empty = the file OpenTripPlanner is built from
    /// (<c>otp/data/warsaw-gtfs.zip</c>), so one download feeds both.
    /// </summary>
    public string? GtfsPath { get; set; }

    public string TimeZoneId { get; set; } = "Europe/Warsaw";

    /// <summary>How often to check whether the GTFS file changed or the day rolled over.</summary>
    public int ScheduleCheckMinutes { get; set; } = 10;
}
