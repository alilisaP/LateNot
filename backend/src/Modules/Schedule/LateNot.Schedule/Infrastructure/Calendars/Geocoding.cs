using System.Collections.Concurrent;
using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace LateNot.Schedule.Infrastructure.Calendars;

public sealed record GeocodeResult(double Latitude, double Longitude);

/// <summary>Turns an address into coordinates. Returns null when the address is unknown; throws <see cref="GeocodingException"/> when the service failed.</summary>
public interface IGeocoder
{
    Task<GeocodeResult?> GeocodeAsync(string query, CancellationToken ct = default);
}

public sealed class GeocodingException(string message, Exception? inner = null) : Exception(message, inner);

public sealed class GeocodingOptions
{
    public const string SectionName = "Geocoding";

    public string BaseUrl { get; set; } = "https://nominatim.openstreetmap.org/";

    /// <summary>Comma-separated ISO country codes to search in; empty searches everywhere.</summary>
    public string CountryCodes { get; set; } = "pl";

    /// <summary>
    /// Optional contact (e.g. an email) added to the User-Agent. Nominatim's usage policy asks clients to identify
    /// themselves; nothing personal is sent unless this is set.
    /// </summary>
    public string? Contact { get; set; }

    /// <summary>Nominatim allows at most one request per second.</summary>
    public int MinIntervalMilliseconds { get; set; } = 1100;
}

/// <summary>Geocoding with OpenStreetMap's Nominatim, following its usage policy: identified client, at most one request a second.</summary>
internal sealed class NominatimGeocoder(HttpClient http, IOptions<GeocodingOptions> options, NominatimThrottle throttle) : IGeocoder
{
    public async Task<GeocodeResult?> GeocodeAsync(string query, CancellationToken ct = default)
    {
        var o = options.Value;
        var url = $"search?format=jsonv2&limit=1&q={Uri.EscapeDataString(query)}"
            + (string.IsNullOrWhiteSpace(o.CountryCodes) ? "" : $"&countrycodes={Uri.EscapeDataString(o.CountryCodes)}");

        await throttle.WaitAsync(TimeSpan.FromMilliseconds(o.MinIntervalMilliseconds), ct);
        try
        {
            var hits = await http.GetFromJsonAsync<List<Hit>>(url, ct);
            if (hits is not { Count: > 0 }) return null;
            return double.TryParse(hits[0].Lat, CultureInfo.InvariantCulture, out var lat)
                && double.TryParse(hits[0].Lon, CultureInfo.InvariantCulture, out var lon)
                ? new GeocodeResult(lat, lon)
                : null;
        }
        catch (Exception e) when (e is HttpRequestException or System.Text.Json.JsonException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            throw new GeocodingException("The geocoding service failed.", e);
        }
    }

    private sealed record Hit([property: JsonPropertyName("lat")] string Lat, [property: JsonPropertyName("lon")] string Lon);
}

/// <summary>Spaces out requests process-wide, whichever scope makes them.</summary>
internal sealed class NominatimThrottle
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTime _nextAllowed = DateTime.MinValue;

    public async Task WaitAsync(TimeSpan interval, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var wait = _nextAllowed - DateTime.UtcNow;
            if (wait > TimeSpan.Zero) await Task.Delay(wait, ct);
            _nextAllowed = DateTime.UtcNow + interval;
        }
        finally
        {
            _gate.Release();
        }
    }
}

/// <summary>Remembers, for a day, addresses the geocoder did not know, so each sync does not ask again.</summary>
internal sealed class UnknownLocationCache(TimeProvider? time = null)
{
    private static readonly TimeSpan Ttl = TimeSpan.FromHours(24);
    private readonly TimeProvider _time = time ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, DateTimeOffset> _unknown = new();

    public bool IsKnownMissing(string key) =>
        _unknown.TryGetValue(key, out var at) && _time.GetUtcNow() - at < Ttl;

    public void MarkMissing(string key) => _unknown[key] = _time.GetUtcNow();
}
