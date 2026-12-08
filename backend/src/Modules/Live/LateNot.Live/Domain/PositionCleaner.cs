using NodaTime;

namespace LateNot.Live.Domain;

/// <summary>Why a reported position was not trusted.</summary>
public enum RejectReason
{
    /// <summary>Older than <see cref="CleaningOptions.MaxAge"/> compared with the feed's own time.</summary>
    Stale,

    /// <summary>Timestamped after the feed itself (clock skew or a corrupt record).</summary>
    FromTheFuture,

    /// <summary>Not in the Warsaw area, or the (0, 0) placeholder some trackers send when they have no fix.</summary>
    OutOfBounds,

    /// <summary>The same vehicle twice in one snapshot (the newer one is kept), or the same timestamp as the last accepted one.</summary>
    Duplicate,

    /// <summary>Older than a position already accepted for this vehicle (out-of-order delivery).</summary>
    OlderThanKnown,

    /// <summary>Implies moving faster than <see cref="CleaningOptions.MaxSpeedMetersPerSecond"/> since the last accepted position.</summary>
    Jump,
}

public sealed record CleaningOptions
{
    /// <summary>The feed median is ~12 s and its 95th percentile ~44 s; a vehicle silent for two minutes is not "live".</summary>
    public Duration MaxAge { get; init; } = Duration.FromSeconds(120);

    public Duration MaxFutureSkew { get; init; } = Duration.FromSeconds(30);

    /// <summary>~130 km/h: faster than any bus or tram in the city, so a bigger implied speed is a bad GPS fix.</summary>
    public double MaxSpeedMetersPerSecond { get; init; } = 36;

    /// <summary>
    /// After this many jumps in a row the new location is believed (the vehicle really was moved, or the old fix was the wrong one),
    /// so one bad baseline can never freeze a vehicle forever.
    /// </summary>
    public int JumpsBeforeReset { get; init; } = 3;

    /// <summary>A vehicle not heard from for this long is forgotten, which bounds memory and starts it fresh when it returns.</summary>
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
/// Turns each raw positions snapshot into trustworthy positions: drops stale, future, out-of-area, duplicate, out-of-order
/// and impossible-jump records. It remembers the last accepted position per vehicle between snapshots, so it is stateful
/// and not thread-safe: one poller owns one instance.
/// </summary>
public sealed class PositionCleaner(CleaningOptions? options = null)
{
    private readonly CleaningOptions _options = options ?? new CleaningOptions();
    private readonly Dictionary<string, Track> _tracks = [];

    /// <summary>The last accepted position of every vehicle still being tracked.</summary>
    public IEnumerable<VehiclePosition> Latest => _tracks.Values.Select(t => t.Last);

    public int TrackedVehicles => _tracks.Count;

    public CleanedPositions Clean(PositionsSnapshot snapshot)
    {
        var rejected = new Dictionary<RejectReason, int>();
        void Reject(RejectReason reason) => rejected[reason] = rejected.GetValueOrDefault(reason) + 1;

        // Within one snapshot a vehicle may appear more than once: only the newest report counts.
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
        // Timestamps are whole seconds, so never divide by less than one.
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
