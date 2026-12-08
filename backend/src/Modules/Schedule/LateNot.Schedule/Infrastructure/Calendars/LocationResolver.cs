using System.Globalization;
using System.Text.RegularExpressions;
using LateNot.Schedule.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace LateNot.Schedule.Infrastructure.Calendars;

internal abstract record LocationResult
{
    public sealed record Found(Place Place) : LocationResult;

    /// <summary>The address is unknown to the geocoder, or the service is failing.</summary>
    public sealed record Unresolved : LocationResult;

    /// <summary>This run has used up its lookups; try again next run.</summary>
    public sealed record Deferred : LocationResult;
}

/// <summary>Finds or creates the <see cref="Place"/> for a calendar event's free-text location.</summary>
internal sealed partial class LocationResolver
{
    private readonly ScheduleDbContext db;
    private readonly IGeocoder geocoder;
    private readonly UnknownLocationCache unknown;
    private readonly ILogger<LocationResolver> logger;

    public LocationResolver(ScheduleDbContext db, IGeocoder geocoder, UnknownLocationCache unknown, ILogger<LocationResolver> logger)
    {
        this.db = db;
        this.geocoder = geocoder;
        this.unknown = unknown;
        this.logger = logger;
    }

    public Session Start(int maxNewLookups) => new(this, maxNewLookups);

    internal sealed class Session(LocationResolver owner, int maxNewLookups)
    {
        private List<Place>? _places;
        private int _lookups;
        private readonly Dictionary<string, LocationResult> _memo = new(StringComparer.OrdinalIgnoreCase);

        public async Task<LocationResult> ResolveAsync(string location, CancellationToken ct)
        {
            var text = Collapse(location);
            if (_memo.TryGetValue(text, out var done)) return done;
            return _memo[text] = await ResolveCoreAsync(text, ct);
        }

        private async Task<LocationResult> ResolveCoreAsync(string text, CancellationToken ct)
        {
            _places ??= await owner.db.Places.ToListAsync(ct);

            // A place the user already has, by its name or by the address it was imported with.
            var known = _places.FirstOrDefault(p =>
                string.Equals(p.Name, text, StringComparison.OrdinalIgnoreCase)
                || p.Address is not null && string.Equals(p.Address, text, StringComparison.OrdinalIgnoreCase));
            if (known is not null) return new LocationResult.Found(known);

            // "52.2297, 21.0122" needs no lookup.
            if (Coordinates().Match(text) is { Success: true } m
                && double.TryParse(m.Groups[1].Value, CultureInfo.InvariantCulture, out var lat)
                && double.TryParse(m.Groups[2].Value, CultureInfo.InvariantCulture, out var lon)
                && lat is >= -90 and <= 90 && lon is >= -180 and <= 180)
                return Add(Trim($"Location {text}", 200), lat, lon, text);

            if (owner.unknown.IsKnownMissing(text)) return new LocationResult.Unresolved();
            if (_lookups >= maxNewLookups) return new LocationResult.Deferred();

            foreach (var query in Candidates(text))
            {
                _lookups++;
                GeocodeResult? hit;
                try
                {
                    hit = await owner.geocoder.GeocodeAsync(query, ct);
                }
                catch (GeocodingException e)
                {
                    owner.logger.LogWarning(e, "Geocoding failed; the location will be retried on the next sync");
                    return new LocationResult.Unresolved();
                }
                if (hit is not null) return Add(Trim(FirstPart(text), 200), hit.Latitude, hit.Longitude, text);
            }

            owner.unknown.MarkMissing(text);
            return new LocationResult.Unresolved();
        }

        private LocationResult Add(string name, double lat, double lon, string address)
        {
            var place = new Place(name, lat, lon, Trim(address, 500));
            owner.db.Places.Add(place);
            _places!.Add(place);
            return new LocationResult.Found(place);
        }
    }

    /// <summary>The full text first, then without the leading venue name ("Warsaw IT School, Twarda 18, ..." → "Twarda 18, ...").</summary>
    internal static IEnumerable<string> Candidates(string text)
    {
        yield return text;
        var comma = text.IndexOf(',');
        if (comma > 0 && comma < text.Length - 1) yield return text[(comma + 1)..].Trim();
    }

    private static string FirstPart(string text)
    {
        var comma = text.IndexOf(',');
        return comma > 0 ? text[..comma].Trim() : text;
    }

    private static string Collapse(string s) => Whitespace().Replace(s.Trim(), " ");

    private static string Trim(string s, int max) => s.Length <= max ? s : s[..max];

    [GeneratedRegex(@"^\s*(-?\d{1,3}(?:\.\d+)?)\s*[,;]\s*(-?\d{1,3}(?:\.\d+)?)\s*$")]
    private static partial Regex Coordinates();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();
}
