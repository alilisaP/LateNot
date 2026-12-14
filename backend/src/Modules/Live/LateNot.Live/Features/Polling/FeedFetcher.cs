namespace LateNot.Live.Features.Polling;

/// <summary>Downloads a feed's raw bytes; throws on failure or timeout.</summary>
public interface IFeedFetcher
{
    Task<byte[]> FetchAsync(Uri url, CancellationToken ct = default);
}

internal sealed class HttpFeedFetcher(HttpClient http) : IFeedFetcher
{
    public async Task<byte[]> FetchAsync(Uri url, CancellationToken ct = default)
    {
        using var response = await http.GetAsync(url, ct);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsByteArrayAsync(ct);
    }
}
