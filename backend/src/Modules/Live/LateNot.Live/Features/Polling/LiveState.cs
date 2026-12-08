using LateNot.Live.Domain;
using NodaTime;

namespace LateNot.Live.Features.Polling;

public sealed record PositionsView(Instant FeedTime, Instant FetchedAt, IReadOnlyList<VehiclePosition> Vehicles, CleaningReport? LastReport)
{
    public static readonly PositionsView Empty = new(Instant.FromUnixTimeSeconds(0), Instant.FromUnixTimeSeconds(0), [], null);
}

public sealed record AlertsView(Instant FeedTime, Instant FetchedAt, IReadOnlyList<ServiceAlert> Alerts)
{
    public static readonly AlertsView Empty = new(Instant.FromUnixTimeSeconds(0), Instant.FromUnixTimeSeconds(0), []);
}

/// <summary>How the last attempts to read one feed went. <see cref="LastSuccess"/> is null until the first success.</summary>
public sealed record FeedHealth(Instant? LastAttempt, Instant? LastSuccess, string? LastError, int ConsecutiveFailures)
{
    public static readonly FeedHealth None = new(null, null, null, 0);
}

/// <summary>
/// The latest cleaned live data, in memory (a database would only add latency; it is rebuilt within seconds after a restart).
/// The poller writes, everything else reads; each view is replaced as a whole, so readers never see a half-updated one.
/// </summary>
public sealed class LiveState
{
    private readonly object _gate = new();
    private PositionsView _positions = PositionsView.Empty;
    private AlertsView _alerts = AlertsView.Empty;
    private FeedHealth _positionsHealth = FeedHealth.None;
    private FeedHealth _alertsHealth = FeedHealth.None;

    public PositionsView Positions { get { lock (_gate) return _positions; } }
    public AlertsView Alerts { get { lock (_gate) return _alerts; } }
    public FeedHealth PositionsHealth { get { lock (_gate) return _positionsHealth; } }
    public FeedHealth AlertsHealth { get { lock (_gate) return _alertsHealth; } }

    public void SetPositions(PositionsView view, Instant now)
    {
        lock (_gate)
        {
            _positions = view;
            _positionsHealth = new FeedHealth(now, now, null, 0);
        }
    }

    public void SetAlerts(AlertsView view, Instant now)
    {
        lock (_gate)
        {
            _alerts = view;
            _alertsHealth = new FeedHealth(now, now, null, 0);
        }
    }

    /// <summary>A failed poll keeps the last good data (it ages visibly through <see cref="FeedHealth"/>) and counts the failure.</summary>
    public void RecordPositionsFailure(string error, Instant now)
    {
        lock (_gate) _positionsHealth = Failed(_positionsHealth, error, now);
    }

    public void RecordAlertsFailure(string error, Instant now)
    {
        lock (_gate) _alertsHealth = Failed(_alertsHealth, error, now);
    }

    private static FeedHealth Failed(FeedHealth previous, string error, Instant now) =>
        previous with { LastAttempt = now, LastError = error, ConsecutiveFailures = previous.ConsecutiveFailures + 1 };
}
