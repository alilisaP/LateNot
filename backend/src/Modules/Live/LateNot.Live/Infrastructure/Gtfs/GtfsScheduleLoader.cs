using System.IO.Compression;
using System.Text;
using LateNot.Live.Domain;
using NodaTime;

namespace LateNot.Live.Infrastructure.Gtfs;

public sealed class GtfsException(string message) : Exception(message);

/// <summary>The timetables of the trips on some service dates, by trip id.</summary>
public sealed class ScheduleIndex(IReadOnlyDictionary<string, ScheduledTrip> trips, IReadOnlyList<LocalDate> dates, Instant loadedAt)
{
    public static readonly ScheduleIndex Empty = new(new Dictionary<string, ScheduledTrip>(), [], Instant.FromUnixTimeSeconds(0));

    private readonly Dictionary<string, ScheduledTrip[]> _blocks = trips.Values
        .GroupBy(t => t.BlockKey)
        .ToDictionary(g => g.Key, g => g.OrderBy(t => t.FirstDeparture).ToArray());

    /// <summary>The trips one vehicle runs in a day, in order (empty for an unknown key). See <see cref="TripId.BlockKey"/>.</summary>
    public IReadOnlyList<ScheduledTrip> Block(string blockKey) => _blocks.GetValueOrDefault(blockKey) ?? [];

    public int TripCount => trips.Count;

    /// <summary>The dates that actually have trips in the loaded file (a stale file lacks the days asked for).</summary>
    public IReadOnlyList<LocalDate> Dates { get; } = dates;

    public Instant LoadedAt { get; } = loadedAt;

    public ScheduledTrip? Find(string tripId) => trips.GetValueOrDefault(tripId);
}

/// <summary>
/// Reads the timetables of a few days out of a static GTFS zip. The Warsaw feed names trips <c>date:line:service:block:time</c>,
/// so the trips of a day are those whose id starts with its date; everything else in the (huge) stop_times file is skipped
/// without being split. Only stop positions and times are kept, as compact structs, so a day is a few tens of MB.
/// </summary>
public static class GtfsScheduleLoader
{
    public static ScheduleIndex Load(string zipPath, IReadOnlyCollection<LocalDate> dates, DateTimeZone zone, Instant now)
    {
        using var stream = File.OpenRead(zipPath);
        return Load(stream, dates, zone, now);
    }

    /// <exception cref="GtfsException">The archive lacks stops.txt or stop_times.txt or their columns.</exception>
    public static ScheduleIndex Load(Stream zip, IReadOnlyCollection<LocalDate> dates, DateTimeZone zone, Instant now)
    {
        using var archive = new ZipArchive(zip, ZipArchiveMode.Read);
        var stops = ReadStops(Open(archive, "stops.txt"));
        var trips = ReadStopTimes(Open(archive, "stop_times.txt"), stops, dates, zone);

        var found = trips.Values.Select(t => t.ServiceDate).Distinct().Order().ToList();
        return new ScheduleIndex(trips, found, now);
    }

    private static StreamReader Open(ZipArchive archive, string name)
    {
        var entry = archive.GetEntry(name) ?? throw new GtfsException($"The GTFS archive has no {name}.");
        return new StreamReader(entry.Open(), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
    }

    private static StopTable ReadStops(StreamReader reader)
    {
        using (reader)
        {
            var header = SplitCsv(reader.ReadLine() ?? throw new GtfsException("stops.txt is empty."));
            int Column(string name) => header.IndexOf(name) is var i and >= 0 ? i : throw new GtfsException($"stops.txt has no {name} column.");
            int id = Column("stop_id"), lat = Column("stop_lat"), lon = Column("stop_lon");

            var ids = new List<string>();
            var lats = new List<double>();
            var lons = new List<double>();
            var seen = new HashSet<string>();
            while (reader.ReadLine() is { } line)
            {
                if (line.Length == 0) continue;
                var f = SplitCsv(line);
                if (f.Count <= Math.Max(id, Math.Max(lat, lon))) continue;
                // Stations without coordinates (and duplicate ids) are useless for locating a vehicle.
                if (!double.TryParse(f[lat], System.Globalization.CultureInfo.InvariantCulture, out var la)
                    || !double.TryParse(f[lon], System.Globalization.CultureInfo.InvariantCulture, out var lo)
                    || !seen.Add(f[id])) continue;
                ids.Add(f[id]);
                lats.Add(la);
                lons.Add(lo);
            }
            return new StopTable([.. ids], [.. lats], [.. lons]);
        }
    }

    private static Dictionary<string, ScheduledTrip> ReadStopTimes(StreamReader reader, StopTable stops, IReadOnlyCollection<LocalDate> dates, DateTimeZone zone)
    {
        using (reader)
        {
            var header = SplitCsv(reader.ReadLine() ?? throw new GtfsException("stop_times.txt is empty."));
            int Column(string name) => header.IndexOf(name) is var i and >= 0 ? i : throw new GtfsException($"stop_times.txt has no {name} column.");
            int tripCol = Column("trip_id"), stopCol = Column("stop_id"), seqCol = Column("stop_sequence"),
                arrCol = Column("arrival_time"), depCol = Column("departure_time");
            var needed = Math.Max(Math.Max(tripCol, stopCol), Math.Max(seqCol, Math.Max(arrCol, depCol)));

            var prefixes = dates.Select(d => d.ToString("uuuu'-'MM'-'dd':'", null)).ToArray();
            var rows = new Dictionary<string, List<(int Sequence, StopTime Time)>>();

            while (reader.ReadLine() is { } line)
            {
                // Cheap rejection first: most rows belong to other days.
                if (!StartsWithAny(line, prefixes)) continue;

                var f = line.Split(',');
                if (f.Length <= needed) continue;
                if (!stops.TryGetIndex(f[stopCol], out var stopIndex)) continue;
                if (!int.TryParse(f[seqCol], out var sequence)) continue;

                var arrival = GtfsTime.ParseSeconds(f[arrCol]);
                var departure = GtfsTime.ParseSeconds(f[depCol]);
                if (arrival is null && departure is null) continue;

                if (!rows.TryGetValue(f[tripCol], out var list)) rows[f[tripCol]] = list = [];
                list.Add((sequence, new StopTime(stopIndex, arrival ?? departure!.Value, departure ?? arrival!.Value)));
            }

            var trips = new Dictionary<string, ScheduledTrip>(rows.Count);
            foreach (var (tripId, list) in rows)
            {
                var parsed = TripId.Parse(tripId);
                if (parsed is null || list.Count < 2) continue;
                list.Sort((a, b) => a.Sequence.CompareTo(b.Sequence));
                trips[tripId] = new ScheduledTrip(tripId, parsed.Route, parsed.ServiceDate,
                    GtfsTime.ServiceDayStart(parsed.ServiceDate, zone), stops, list.Select(x => x.Time).ToArray());
            }
            return trips;
        }
    }

    private static bool StartsWithAny(string line, string[] prefixes)
    {
        foreach (var prefix in prefixes)
            if (line.StartsWith(prefix, StringComparison.Ordinal)) return true;
        return false;
    }

    /// <summary>Splits one CSV line, honouring double-quoted fields (stop names contain commas) and "" escapes.</summary>
    internal static List<string> SplitCsv(string line)
    {
        var fields = new List<string>();
        var current = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"') { current.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else current.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { fields.Add(current.ToString()); current.Clear(); }
            else current.Append(c);
        }
        fields.Add(current.ToString().TrimEnd('\r'));
        return fields;
    }
}
