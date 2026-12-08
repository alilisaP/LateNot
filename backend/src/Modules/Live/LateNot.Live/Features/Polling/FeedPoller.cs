using LateNot.Live.Domain;
using LateNot.Live.Infrastructure.Feeds;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NodaTime;

namespace LateNot.Live.Features.Polling;

/// <summary>
/// One poll of each feed: download, parse, clean, store. A failed poll never throws and never wipes good data.
/// Holds the stateful <see cref="PositionCleaner"/>, so there must be exactly one instance and one caller at a time per feed.
/// </summary>
public sealed class FeedPoller(
    IFeedFetcher fetcher,
    PositionCleaner cleaner,
    LiveState state,
    IClock clock,
    IOptions<LiveOptions> options,
    ILogger<FeedPoller> logger)
{
    /// <summary>Returns whether the poll succeeded.</summary>
    public async Task<bool> PollPositionsAsync(CancellationToken ct = default)
    {
        var now = clock.GetCurrentInstant();
        try
        {
            var bytes = await fetcher.FetchAsync(new Uri(options.Value.VehiclesUrl), ct);
            var snapshot = GtfsRealtimeParser.ParsePositions(bytes);
            var cleaned = cleaner.Clean(snapshot);

            // The cleaner remembers vehicles between polls, so show all of them, not only those that moved in this snapshot.
            state.SetPositions(new PositionsView(cleaned.FeedTime, now, cleaner.Latest.ToList(), cleaned.Report), now);
            logger.LogDebug("Positions: {Accepted}/{Received} accepted, {Tracked} tracked", cleaned.Report.Accepted, cleaned.Report.Received, cleaner.TrackedVehicles);
            return true;
        }
        catch (Exception e) when (IsFeedFailure(e, ct))
        {
            state.RecordPositionsFailure(e.Message, now);
            logger.LogWarning("Reading the vehicle positions feed failed: {Message}", e.Message);
            return false;
        }
    }

    public async Task<bool> PollAlertsAsync(CancellationToken ct = default)
    {
        var now = clock.GetCurrentInstant();
        try
        {
            var bytes = await fetcher.FetchAsync(new Uri(options.Value.AlertsUrl), ct);
            var snapshot = GtfsRealtimeParser.ParseAlerts(bytes);
            state.SetAlerts(new AlertsView(snapshot.FeedTime, now, snapshot.Alerts), now);
            logger.LogDebug("Alerts: {Count} in the feed", snapshot.Alerts.Count);
            return true;
        }
        catch (Exception e) when (IsFeedFailure(e, ct))
        {
            state.RecordAlertsFailure(e.Message, now);
            logger.LogWarning("Reading the alerts feed failed: {Message}", e.Message);
            return false;
        }
    }

    // Shutdown is not a failure; everything else that goes wrong while reading a feed is.
    private static bool IsFeedFailure(Exception e, CancellationToken ct) =>
        !ct.IsCancellationRequested && e is HttpRequestException or TaskCanceledException or InvalidFeedException;
}
