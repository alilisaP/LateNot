namespace LateNot.Live.Features.Polling;

public sealed class LiveOptions
{
    public const string SectionName = "Live";

    /// <summary>False stops polling (the integration tests do).</summary>
    public bool Enabled { get; set; } = true;

    public string VehiclesUrl { get; set; } = "https://mkuran.pl/gtfs/warsaw/vehicles.pb";
    public string AlertsUrl { get; set; } = "https://mkuran.pl/gtfs/warsaw/alerts.pb";

    /// <summary>The feed is about 12 s behind, so polling faster gains nothing.</summary>
    public int PositionsIntervalSeconds { get; set; } = 15;

    public int AlertsIntervalSeconds { get; set; } = 60;

    /// <summary>The static GTFS zip; empty uses the file OpenTripPlanner is built from.</summary>
    public string? GtfsPath { get; set; }

    public string TimeZoneId { get; set; } = "Europe/Warsaw";

    /// <summary>How often to check whether the file changed or the day rolled over.</summary>
    public int ScheduleCheckMinutes { get; set; } = 10;
}
