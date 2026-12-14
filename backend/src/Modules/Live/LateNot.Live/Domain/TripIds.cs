using System.Text.RegularExpressions;
using NodaTime;
using NodaTime.Text;

namespace LateNot.Live.Domain;

/// <summary>The parts of a Warsaw trip id, <c>2026-12-08:15:PcS:3:1919</c>: date, line, service, block, start time.</summary>
public sealed record TripId(string Full, LocalDate ServiceDate, string Route)
{
    /// <summary>The trip id without its start time (<c>2026-12-08:15:PcS:3</c>): one vehicle runs all trips of a block.</summary>
    public string BlockKey => Full[..Full.LastIndexOf(':')];

    private static readonly Regex DatePrefix = new(@"\d{4}-\d{2}-\d{2}:", RegexOptions.Compiled);

    /// <summary>Accepts a plain or feed-prefixed id; null when it is not a dated Warsaw trip id (e.g. the metro's).</summary>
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

/// <summary>GTFS times are counted from the service day's start and can pass 24:00:00.</summary>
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

    /// <summary>When the service day starts: noon minus 12 h, which is not midnight on clock-change days.</summary>
    public static Instant ServiceDayStart(LocalDate date, DateTimeZone zone) =>
        date.At(new LocalTime(12, 0)).InZoneLeniently(zone).ToInstant() - Duration.FromHours(12);
}
