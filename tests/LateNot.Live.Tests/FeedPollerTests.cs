using Google.Protobuf;
using LateNot.Live.Domain;
using LateNot.Live.Features.Polling;
using LateNot.Live.Features.Status;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NodaTime;
using TransitRealtime;

namespace LateNot.Live.Tests;

public class FeedPollerTests
{
    private static readonly Instant Now = Instant.FromUtc(2026, 12, 8, 12, 0);

    private readonly FakeFetcher _fetcher = new();
    private readonly FakeClock _clock = new(Now);
    private readonly LiveState _state = new();
    private readonly FeedPoller _poller;

    public FeedPollerTests()
    {
        _poller = new FeedPoller(_fetcher, new PositionCleaner(), _state, _clock, Options.Create(new LiveOptions()),
            NullLogger<FeedPoller>.Instance);
    }

    private static byte[] PositionsFeed(long feedSeconds, params (string Id, double Lat, double Lon, long Seconds)[] vehicles)
    {
        var feed = new FeedMessage { Header = new FeedHeader { GtfsRealtimeVersion = "2.0", Timestamp = (ulong)feedSeconds } };
        foreach (var (id, lat, lon, seconds) in vehicles)
            feed.Entity.Add(new FeedEntity
            {
                Id = id,
                Vehicle = new TransitRealtime.VehiclePosition
                {
                    Position = new Position { Latitude = (float)lat, Longitude = (float)lon },
                    Vehicle = new VehicleDescriptor { Id = id },
                    Trip = new TripDescriptor { TripId = "trip-" + id },
                    Timestamp = (ulong)seconds,
                },
            });
        return feed.ToByteArray();
    }

    private static byte[] AlertsFeed(params string[] ids)
    {
        var feed = new FeedMessage { Header = new FeedHeader { GtfsRealtimeVersion = "2.0", Timestamp = (ulong)Now.ToUnixTimeSeconds() } };
        foreach (var id in ids)
            feed.Entity.Add(new FeedEntity { Id = id, Alert = new Alert { HeaderText = new TranslatedString() } });
        return feed.ToByteArray();
    }

    private static long At(int secondsAfterNow) => Now.ToUnixTimeSeconds() + secondsAfterNow;

    [Fact]
    public async Task Stores_cleaned_positions_and_marks_the_feed_healthy()
    {
        _fetcher.Next = PositionsFeed(At(0), ("a", 52.23, 21.0, At(-5)), ("b", 52.24, 21.0, At(-300)));

        var ok = await _poller.PollPositionsAsync();

        Assert.True(ok);
        var view = _state.Positions;
        Assert.Equal(["a"], view.Vehicles.Select(v => v.VehicleId)); // b is stale
        Assert.Equal(Instant.FromUnixTimeSeconds(At(0)), view.FeedTime);
        Assert.Equal(Now, view.FetchedAt);
        Assert.Equal(2, view.LastReport!.Received);
        Assert.Equal(1, view.LastReport.Accepted);
        Assert.Equal(new FeedHealth(Now, Now, null, 0), _state.PositionsHealth);
    }

    [Fact]
    public async Task Keeps_vehicles_that_did_not_report_again_in_the_next_poll()
    {
        _fetcher.Next = PositionsFeed(At(0), ("a", 52.23, 21.0, At(-5)), ("b", 52.24, 21.0, At(-5)));
        await _poller.PollPositionsAsync();

        _clock.Now = Now + Duration.FromSeconds(15);
        _fetcher.Next = PositionsFeed(At(15), ("a", 52.2301, 21.0, At(10)));
        await _poller.PollPositionsAsync();

        Assert.Equal(["a", "b"], _state.Positions.Vehicles.Select(v => v.VehicleId).Order());
        Assert.Equal(52.2301, _state.Positions.Vehicles.Single(v => v.VehicleId == "a").Latitude, 4);
    }

    [Fact]
    public async Task A_failed_poll_keeps_the_last_good_data_and_counts_the_failure()
    {
        _fetcher.Next = PositionsFeed(At(0), ("a", 52.23, 21.0, At(-5)));
        await _poller.PollPositionsAsync();

        _clock.Now = Now + Duration.FromSeconds(15);
        _fetcher.Error = new HttpRequestException("503");
        var ok = await _poller.PollPositionsAsync();
        _clock.Now = Now + Duration.FromSeconds(30);
        await _poller.PollPositionsAsync();

        Assert.False(ok);
        Assert.Single(_state.Positions.Vehicles);
        var health = _state.PositionsHealth;
        Assert.Equal(Now, health.LastSuccess);
        Assert.Equal(Now + Duration.FromSeconds(30), health.LastAttempt);
        Assert.Equal("503", health.LastError);
        Assert.Equal(2, health.ConsecutiveFailures);
    }

    [Fact]
    public async Task Recovery_resets_the_failure_count()
    {
        _fetcher.Error = new HttpRequestException("down");
        await _poller.PollPositionsAsync();
        _fetcher.Error = null;
        _fetcher.Next = PositionsFeed(At(0), ("a", 52.23, 21.0, At(-5)));

        await _poller.PollPositionsAsync();

        Assert.Equal(0, _state.PositionsHealth.ConsecutiveFailures);
        Assert.Null(_state.PositionsHealth.LastError);
    }

    [Fact]
    public async Task A_web_page_instead_of_a_feed_is_a_failure_not_a_crash()
    {
        _fetcher.Next = "<html>Service unavailable</html>"u8.ToArray();

        var ok = await _poller.PollPositionsAsync();

        Assert.False(ok);
        Assert.Empty(_state.Positions.Vehicles);
        Assert.Equal(1, _state.PositionsHealth.ConsecutiveFailures);
    }

    [Fact]
    public async Task A_timeout_is_a_failure()
    {
        _fetcher.Error = new TaskCanceledException("timed out");
        Assert.False(await _poller.PollPositionsAsync());
    }

    [Fact]
    public async Task Shutdown_is_not_swallowed_as_a_feed_failure()
    {
        using var cts = new CancellationTokenSource();
        await cts.CancelAsync();
        _fetcher.Error = new TaskCanceledException();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _poller.PollPositionsAsync(cts.Token));
        Assert.Equal(0, _state.PositionsHealth.ConsecutiveFailures);
    }

    [Fact]
    public async Task Polls_the_configured_urls()
    {
        _fetcher.Next = PositionsFeed(At(0));
        await _poller.PollPositionsAsync();
        _fetcher.Next = AlertsFeed();
        await _poller.PollAlertsAsync();

        Assert.Equal([new Uri(new LiveOptions().VehiclesUrl), new Uri(new LiveOptions().AlertsUrl)], _fetcher.Requested);
    }

    [Fact]
    public async Task Stores_alerts_independently_of_positions()
    {
        _fetcher.Next = AlertsFeed("a1", "a2");
        var ok = await _poller.PollAlertsAsync();

        Assert.True(ok);
        Assert.Equal(["a1", "a2"], _state.Alerts.Alerts.Select(a => a.Id));
        Assert.Equal(Now, _state.AlertsHealth.LastSuccess);
        Assert.Null(_state.PositionsHealth.LastAttempt);
    }

    [Fact]
    public async Task A_failed_alerts_poll_keeps_the_previous_alerts()
    {
        _fetcher.Next = AlertsFeed("a1");
        await _poller.PollAlertsAsync();
        _fetcher.Error = new HttpRequestException("down");

        Assert.False(await _poller.PollAlertsAsync());

        Assert.Equal(["a1"], _state.Alerts.Alerts.Select(a => a.Id));
        Assert.Equal(1, _state.AlertsHealth.ConsecutiveFailures);
    }

    [Theory]
    [InlineData(15, 0, 15)]
    [InlineData(15, 1, 30)]
    [InlineData(15, 2, 60)]
    [InlineData(15, 3, 120)]
    [InlineData(15, 10, 120)] // capped at two minutes
    [InlineData(300, 5, 300)] // an interval longer than the cap is never shortened
    public void Backoff_doubles_per_failure_up_to_two_minutes(int intervalSeconds, int failures, int expectedSeconds)
        => Assert.Equal(TimeSpan.FromSeconds(expectedSeconds), PollBackoff.Delay(TimeSpan.FromSeconds(intervalSeconds), failures));

    [Fact]
    public void Attribution_names_the_city_and_the_download_time()
    {
        var text = Attribution.ForPositions(Instant.FromUtc(2026, 12, 8, 19, 4));

        Assert.Contains("Miasto Stołeczne Warszawa", text);
        Assert.Contains("2026-12-08 19:04 UTC", text);
        Assert.Contains("http://api.um.warszawa.pl", text);
    }

    [Fact]
    public void Attribution_before_the_first_download_has_no_date()
        => Assert.DoesNotContain("pobrano", Attribution.ForPositions(Instant.FromUnixTimeSeconds(0)));

    private sealed class FakeFetcher : IFeedFetcher
    {
        public byte[] Next { get; set; } = [];
        public Exception? Error { get; set; }
        public List<Uri> Requested { get; } = [];

        public Task<byte[]> FetchAsync(Uri url, CancellationToken ct = default)
        {
            Requested.Add(url);
            ct.ThrowIfCancellationRequested();
            return Error is null ? Task.FromResult(Next) : Task.FromException<byte[]>(Error);
        }
    }

    private sealed class FakeClock(Instant now) : IClock
    {
        public Instant Now { get; set; } = now;
        public Instant GetCurrentInstant() => Now;
    }
}
