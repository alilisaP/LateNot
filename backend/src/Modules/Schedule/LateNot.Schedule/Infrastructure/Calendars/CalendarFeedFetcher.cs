using System.Text;

namespace LateNot.Schedule.Infrastructure.Calendars;

public interface ICalendarFetcher
{
    /// <summary>Downloads the feed. Throws <see cref="CalendarFetchException"/>, whose message never contains the address.</summary>
    Task<string> FetchAsync(Uri url, CancellationToken ct = default);
}

public sealed class CalendarFetchException(string message, Exception? inner = null) : Exception(message, inner);

/// <summary>
/// Fetches a feed with a size limit. The address is a secret, so errors are reported without it and the HTTP client's
/// own request logging is switched off at registration.
/// </summary>
internal sealed class CalendarFeedFetcher(HttpClient http) : ICalendarFetcher
{
    public const long MaxBytes = 10 * 1024 * 1024;

    public async Task<string> FetchAsync(Uri url, CancellationToken ct = default)
    {
        try
        {
            using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            if (!response.IsSuccessStatusCode)
                throw new CalendarFetchException($"The calendar server answered {(int)response.StatusCode}.");
            if (response.Content.Headers.ContentLength > MaxBytes)
                throw new CalendarFetchException("The calendar file is too large.");

            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            using var buffer = new MemoryStream();
            var chunk = new byte[81920];
            int read;
            while ((read = await stream.ReadAsync(chunk, ct)) > 0)
            {
                buffer.Write(chunk, 0, read);
                if (buffer.Length > MaxBytes) throw new CalendarFetchException("The calendar file is too large.");
            }
            return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            // Not e.Message: some HTTP errors echo the request address.
            throw new CalendarFetchException("The calendar server could not be reached.", e.GetType() == typeof(HttpRequestException) ? null : e);
        }
    }
}
