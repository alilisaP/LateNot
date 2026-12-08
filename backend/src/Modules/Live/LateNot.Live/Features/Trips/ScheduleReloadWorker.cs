using LateNot.Live.Features.Polling;
using LateNot.Live.Infrastructure.Gtfs;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NodaTime;

namespace LateNot.Live.Features.Trips;

/// <summary>Loads the static timetables for yesterday, today and tomorrow, and again when the file changes or the day rolls over.</summary>
internal sealed class ScheduleReloadWorker(
    ScheduleIndexHolder holder,
    IClock clock,
    IOptions<LiveOptions> options,
    IHostEnvironment environment,
    ILogger<ScheduleReloadWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        var interval = TimeSpan.FromMinutes(Math.Max(1, options.Value.ScheduleCheckMinutes));
        try
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    // Reading hundreds of MB is CPU work: keep it off the request threads.
                    await Task.Run(CheckOnce, ct);
                }
                catch (Exception e) when (!ct.IsCancellationRequested)
                {
                    holder.RecordError(e.Message);
                    logger.LogWarning(e, "Loading the static timetables failed; trying again in {Minutes} min", interval.TotalMinutes);
                }
                await Task.Delay(interval, ct);
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Shutting down.
        }
    }

    internal void CheckOnce()
    {
        var zone = DateTimeZoneProviders.Tzdb[options.Value.TimeZoneId];
        var today = clock.GetCurrentInstant().InZone(zone).Date;
        // Yesterday matters because night trips run past midnight under yesterday's service date.
        IReadOnlyList<LocalDate> wanted = [today.PlusDays(-1), today, today.PlusDays(1)];

        var path = GtfsPathResolver.Resolve(options.Value.GtfsPath, environment.ContentRootPath, AppContext.BaseDirectory);
        if (path is null)
        {
            holder.RecordError("No static GTFS file found (set Live:GtfsPath, or run otp/fetch-data.sh).");
            return;
        }

        var written = File.GetLastWriteTimeUtc(path);
        if (!holder.NeedsReload(written, wanted)) return;

        var started = System.Diagnostics.Stopwatch.StartNew();
        var index = GtfsScheduleLoader.Load(path, wanted, zone, clock.GetCurrentInstant());
        holder.Set(index, written, wanted);

        logger.LogInformation("Loaded {Trips} scheduled trips for {Dates} in {Seconds:F1} s",
            index.TripCount, string.Join(", ", index.Dates), started.Elapsed.TotalSeconds);
        if (!index.Dates.Contains(today))
            logger.LogWarning("The static GTFS has no trips for today ({Today}); it is out of date. Refresh it (otp/fetch-data.sh) to get delays.", today);
    }
}

internal static class GtfsPathResolver
{
    private const string DefaultRelativePath = "otp/data/warsaw-gtfs.zip";

    /// <summary>The configured path, else the file OpenTripPlanner is built from, found by walking up from the app's folders.</summary>
    public static string? Resolve(string? configured, params string[] startDirectories)
    {
        if (!string.IsNullOrWhiteSpace(configured)) return File.Exists(configured) ? configured : null;

        foreach (var start in startDirectories)
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
            {
                var candidate = Path.Combine(dir.FullName, DefaultRelativePath);
                if (File.Exists(candidate)) return candidate;
            }
        return null;
    }
}
