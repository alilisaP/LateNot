using LateNot.Schedule.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using NodaTime;

namespace LateNot.Schedule.Infrastructure.Calendars;

/// <summary>
/// Keeps linked calendars up to date. Single-user, like the reminder worker: each tick runs as the one configured user.
/// A calendar is due every <see cref="CalendarSyncOptions.IntervalMinutes"/>, or after a minute while it still has
/// locations waiting to be looked up.
/// </summary>
internal sealed class CalendarSyncWorker(
    IServiceScopeFactory scopes, IClock clock, IOptions<CalendarSyncOptions> options, ILogger<CalendarSyncWorker> logger)
    : BackgroundService
{
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(60);
    private static readonly Duration CatchUp = Duration.FromMinutes(1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Tick);
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await RunDueAsync(scope.ServiceProvider, stoppingToken);
            }
            catch (Exception e) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogError(e, "Calendar sync tick failed");
            }
        }
        while (await WaitAsync(timer, stoppingToken));
    }

    internal async Task RunDueAsync(IServiceProvider services, CancellationToken ct)
    {
        var db = services.GetRequiredService<ScheduleDbContext>();
        var sync = services.GetRequiredService<CalendarSyncService>();
        var now = clock.GetCurrentInstant();
        var interval = Duration.FromMinutes(options.Value.IntervalMinutes);

        foreach (var source in await db.CalendarSources.ToListAsync(ct))
        {
            var age = source.LastSyncedAt is { } last ? now - last : (Duration?)null;
            var due = age is null || age >= interval || source.PendingLocations > 0 && age >= CatchUp;
            if (!due) continue;

            try
            {
                await sync.SyncAsync(source, ct);
            }
            catch (Exception e) when (e is CalendarFetchException or InvalidCalendarException)
            {
                // Already recorded on the source and logged by the service.
            }
        }
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken ct)
    {
        try { return await timer.WaitForNextTickAsync(ct); }
        catch (OperationCanceledException) { return false; }
    }
}
