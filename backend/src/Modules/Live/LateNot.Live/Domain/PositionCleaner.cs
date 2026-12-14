using NodaTime;

namespace LateNot.Live.Domain;

/// <summary>Why a position was not trusted.</summary>
public enum RejectReason
{
    /// <summary>Older than MaxAge compared with the feed's time.</summary>
    Stale,

    /// <summary>Timestamped after the feed itself.</summary>
    FromTheFuture,

    /// <summary>Outside Warsaw, or the (0, 0) placeholder.</summary>
    OutOfBounds,

    /// <summary>Twice in one snapshot (newer kept), or the same timestamp as the last accepted one.</summary>
    Duplicate,

    /// <summary>Older than an already accepted position.</summary>
    OlderThanKnown,

    /// <summary>Implies a speed above the maximum.</summary>
    Jump,
}

public sealed record CleaningOptions
{
    /// <summary>Older positions are not "live".</summary>
    public Duration MaxAge { get; init; } = Duration.FromSeconds(120);

    public Duration MaxFutureSkew { get; init; } = Duration.FromSeconds(30);

    /// <summary>About 130 km/h: faster than any bus or tram, so a bad fix.</summary>
    public double MaxSpeedMetersPerSecond { get; init; } = 36;

    /// <summary>After this many jumps in a row the new location is believed, so one bad baseline cannot freeze a vehicle.</summary>
    public int JumpsBeforeReset { get; init; } = 3;

    /// <summary>A vehicle silent this long is forgotten, which bounds memory.</summary>
    public Duration TrackRetention { get; init; } = Duration.FromMinutes(10);

    public double MinLatitude { get; init; } = 51.6;
    public double MaxLatitude { get; init; } = 52.8;
    public double MinLongitude { get; init; } = 20.3;
    public double MaxLongitude { get; init; } = 21.7;
}

public sealed record CleaningReport(int Received, int Accepted, IReadOnlyDictionary<RejectReason, int> Rejected)
{
    public int RejectedTotal => Rejected.Values.Sum();
}

public sealed record CleanedPositions(Instant FeedTime, IReadOnlyList<VehiclePosition> Positions, CleaningReport Report);

/// <summary>
/// Drops stale, future, out-of-area, duplicate, out-of-order and impossible-jump positions. Stateful and not thread-safe:
/// one poller owns one instance.
/// </summary>
public sealed class PositionCleaner(CleaningOptions? options = null)
{
    private readonly CleaningOptions _options = options ?? new CleaningOptions();
    private readonly Dictionary<string, Track> _tracks = [];

    /// <summary>The last accepted position per tracked vehicle.</summary>
    public IEnumerable<VehiclePosition> Latest => _tracks.Values.Select(t => t.Last);

    public int TrackedVehicles => _tracks.Count;

    public CleanedPositions Clean(PositionsSnapshot snapshot)
    {
        var rejected = new Dictionary<RejectReason, int>();
        void Reject(RejectReason reason) => rejected[reason] = rejected.GetValueOrDefault(reason) + 1;

        // A vehicle may appear twice in one snapshot: only the newest counts.
        var candidates = new List<VehiclePosition>();
        foreach (var group in snapshot.Positions.GroupBy(p => p.VehicleId))
        {
            var newest = group.MaxBy(p => p.Timestamp)!;
            candidates.Add(newest);
            for (var i = 1; i < group.Count(); i++) Reject(RejectReason.Duplicate);
        }

        var accepted = new List<VehiclePosition>();
        foreach (var position in candidates)
        {
            if (!InBounds(position)) { Reject(RejectReason.OutOfBounds); continue; }
            if (snapshot.FeedTime - position.Timestamp > _options.MaxAge) { Reject(RejectReason.Stale); continue; }
            if (position.Timestamp - snapshot.FeedTime > _options.MaxFutureSkew) { Reject(RejectReason.FromTheFuture); continue; }

            if (_tracks.TryGetValue(position.VehicleId, out var track))
            {
                if (position.Timestamp == track.Last.Timestamp) { Reject(RejectReason.Duplicate); continue; }
                if (position.Timestamp < track.Last.Timestamp) { Reject(RejectReason.OlderThanKnown); continue; }

                if (IsJump(track.Last, position) && track.Jumps + 1 < _options.JumpsBeforeReset)
                {
                    track.Jumps++;
                    Reject(RejectReason.Jump);
                    continue;
                }

                track.Last = position;
                track.Jumps = 0;
            }
            else
            {
                _tracks[position.VehicleId] = new Track(position);
            }

            accepted.Add(position);
        }

        Forget(snapshot.FeedTime);

        var report = new CleaningReport(snapshot.Positions.Count, accepted.Count, rejected);
        return new CleanedPositions(snapshot.FeedTime, accepted, report);
    }

    private bool InBounds(VehiclePosition p) =>
        p.Latitude >= _options.MinLatitude && p.Latitude <= _options.MaxLatitude
        && p.Longitude >= _options.MinLongitude && p.Longitude <= _options.MaxLongitude;

    private bool IsJump(VehiclePosition from, VehiclePosition to)
    {
        var meters = GeoMath.DistanceMeters(from.Latitude, from.Longitude, to.Latitude, to.Longitude);
        // Timestamps are whole seconds: never divide by less than one.
        var seconds = Math.Max(1.0, (to.Timestamp - from.Timestamp).TotalSeconds);
        return meters / seconds > _options.MaxSpeedMetersPerSecond;
    }

    private void Forget(Instant feedTime)
    {
        foreach (var id in _tracks.Where(t => feedTime - t.Value.Last.Timestamp > _options.TrackRetention).Select(t => t.Key).ToList())
            _tracks.Remove(id);
    }

    private sealed class Track(VehiclePosition last)
    {
        public VehiclePosition Last { get; set; } = last;
        public int Jumps { get; set; }
    }
}
