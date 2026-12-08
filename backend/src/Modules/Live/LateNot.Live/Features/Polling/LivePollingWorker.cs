using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LateNot.Live.Features.Polling;

/// <summary>Polls the positions and alerts feeds on their own schedules, backing off while a feed keeps failing.</summary>
internal sealed class LivePollingWorker(FeedPoller poller, IOptions<LiveOptions> options, ILogger<LivePollingWorker> logger) : BackgroundService
{
    protected override Task ExecuteAsync(CancellationToken stoppingToken) => Task.WhenAll(
        Loop("positions", poller.PollPositionsAsync, TimeSpan.FromSeconds(Math.Max(5, options.Value.PositionsIntervalSeconds)), stoppingToken),
        Loop("alerts", poller.PollAlertsAsync, TimeSpan.FromSeconds(Math.Max(15, options.Value.AlertsIntervalSeconds)), stoppingToken));

    private async Task Loop(string name, Func<CancellationToken, Task<bool>> poll, TimeSpan interval, CancellationToken ct)
    {
        var failures = 0;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                bool ok;
                try
                {
                    ok = await poll(ct);
                }
                catch (Exception e) when (!ct.IsCancellationRequested)
                {
                    // The poller handles feed errors itself; this is a bug, and the loop must survive it.
                    logger.LogError(e, "Unexpected error polling {Feed}", name);
                    ok = false;
                }

                failures = ok ? 0 : failures + 1;
                await Task.Delay(PollBackoff.Delay(interval, failures), ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Shutting down.
        }
    }
}
