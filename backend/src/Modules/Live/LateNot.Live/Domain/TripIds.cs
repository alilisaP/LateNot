using System.Text.RegularExpressions;
using NodaTime;
using NodaTime.Text;

namespace LateNot.Live.Domain;

/// <summary>The parts of a Warsaw GTFS trip id, <c>2026-12-08:15:PcS:3:1919</c>: service date, line, service, block, start time.</summary>
public sealed record TripId(string Full, LocalDate ServiceDate, string Route)
{
    /// <summary>
    /// Identifies the vehicle's duty for the day: the trip id without its last part (the start time), i.e. date, line,
    /// service and block, <c>2026-12-08:15:PcS:3</c>. One vehicle runs all trips of a block one after another, and the feed
    /// names the vehicle after it (<c>V/15/3</c>), so trips of one block share a vehicle.
    /// </summary>
    public string BlockKey => Full[..Full.LastIndexOf(':')];

    private static readonly Regex DatePrefix = new(@"\d{4}-\d{2}-\d{2}:", RegexOptions.Compiled);

    /// <summary>
    /// Accepts a plain id or one with a feed prefix in front (OpenTripPlanner calls trips <c>feedId:tripId</c>).
    /// Null when the text does not look like a dated Warsaw trip id (e.g. the metro's, which have no date).
    /// </summary>
    public static TripId? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var match = DatePrefix.Match(text);
        if (!match.Success) return null;

        var full = text[match.Index..];
        var parts = full.Split(':');
        if (parts.Length < 2 || string.IsNullOrWhiteSpace(parts[1])) return null;

        var date = LocalDatePattern.Iso.Parse(parts[0]);
        return date.Success ? new TripId(full, date.Value, parts[1]) : null;
    }
}

/// <summary>GTFS times are <c>HH:MM:SS</c> counted from the service day's start, so they can pass 24:00:00 for trips that run after midnight.</summary>
public static class GtfsTime
{
    public static int? ParseSeconds(ReadOnlySpan<char> text)
    {
        text = text.Trim();
        var first = text.IndexOf(':');
        if (first <= 0) return null;
        var rest = text[(first + 1)..];
        var second = rest.IndexOf(':');
        if (second <= 0) return null;

        if (!int.TryParse(text[..first], out var h)
            || !int.TryParse(rest[..second], out var m)
            || !int.TryParse(rest[(second + 1)..], out var s)
            || h < 0 || m is < 0 or > 59 || s is < 0 or > 59)
            return null;
        return h * 3600 + m * 60 + s;
    }

    /// <summary>
    /// When the service day's clock starts. The spec says "noon minus 12 hours", which is midnight except on the days the
    /// clocks change (then it is 01:00 or 23:00 local), so that times past midnight line up with the real schedule.
    /// </summary>
    public static Instant ServiceDayStart(LocalDate date, DateTimeZone zone) =>
        date.At(new LocalTime(12, 0)).InZoneLeniently(zone).ToInstant() - Duration.FromHours(12);
}
