using Google.Protobuf;
using LateNot.Live.Domain;
using NodaTime;
using TransitRealtime;
using VehiclePosition = LateNot.Live.Domain.VehiclePosition;

namespace LateNot.Live.Infrastructure.Feeds;

/// <summary>Turns raw GTFS-Realtime protobuf into our own types. Pure: no I/O, so it is tested on recorded snapshots.</summary>
public static class GtfsRealtimeParser
{
    /// <exception cref="InvalidFeedException">The bytes are not a GTFS-Realtime feed.</exception>
    public static PositionsSnapshot ParsePositions(ReadOnlySpan<byte> bytes)
    {
        var feed = Read(bytes);
        var positions = new List<VehiclePosition>();
        foreach (var entity in feed.Entity)
        {
            var v = entity.Vehicle;
            if (v?.Position is null || !v.Position.HasLatitude || !v.Position.HasLongitude) continue;

            var id = FirstNonBlank(v.Vehicle?.Id, v.Vehicle?.Label, entity.Id);
            if (id is null) continue;

            positions.Add(new VehiclePosition(
                id,
                Blank(v.Trip?.TripId),
                Blank(v.Trip?.RouteId),
                Blank(v.Vehicle?.Label),
                v.Position.Latitude,
                v.Position.Longitude,
                // A vehicle without its own timestamp is taken to be as fresh as the feed.
                v.HasTimestamp ? Instant.FromUnixTimeSeconds((long)v.Timestamp) : FeedTime(feed),
                v.Position.HasBearing ? v.Position.Bearing : null));
        }
        return new PositionsSnapshot(FeedTime(feed), positions);
    }

    /// <exception cref="InvalidFeedException">The bytes are not a GTFS-Realtime feed.</exception>
    public static AlertsSnapshot ParseAlerts(ReadOnlySpan<byte> bytes)
    {
        var feed = Read(bytes);
        var alerts = new List<ServiceAlert>();
        foreach (var entity in feed.Entity)
        {
            var a = entity.Alert;
            if (a is null) continue;

            var informed = a.InformedEntity;
            alerts.Add(new ServiceAlert(
                entity.Id,
                Map(a.HasEffect ? a.Effect : Alert.Types.Effect.UnknownEffect),
                Text(a.HeaderText) ?? "",
                Text(a.DescriptionText),
                Periods(a),
                Distinct(informed.Select(e => e.RouteId)),
                Distinct(informed.Select(e => e.StopId)),
                Distinct(informed.Select(e => e.Trip?.TripId))));
        }
        return new AlertsSnapshot(FeedTime(feed), alerts);
    }

    /// <summary>The newer <c>impact_period</c> when the feed uses it, otherwise the deprecated <c>active_period</c> (still common).</summary>
    private static List<AlertPeriod> Periods(Alert alert)
    {
#pragma warning disable CS0612 // active_period is deprecated in the spec, but feeds in the wild still send it
        var ranges = alert.ImpactPeriod.Count > 0 ? alert.ImpactPeriod : alert.ActivePeriod;
#pragma warning restore CS0612
        return ranges.Select(p => new AlertPeriod(
            p.HasStart && p.Start > 0 ? Instant.FromUnixTimeSeconds((long)p.Start) : null,
            p.HasEnd && p.End > 0 ? Instant.FromUnixTimeSeconds((long)p.End) : null)).ToList();
    }

    private static FeedMessage Read(ReadOnlySpan<byte> bytes)
    {
        try
        {
            return FeedMessage.Parser.ParseFrom(bytes);
        }
        catch (InvalidProtocolBufferException e)
        {
            throw new InvalidFeedException("The response is not a GTFS-Realtime feed.", e);
        }
    }

    private static Instant FeedTime(FeedMessage feed) =>
        feed.Header.HasTimestamp ? Instant.FromUnixTimeSeconds((long)feed.Header.Timestamp) : Instant.FromUnixTimeSeconds(0);

    private static AlertEffect Map(Alert.Types.Effect effect) => effect switch
    {
        Alert.Types.Effect.NoService => AlertEffect.NoService,
        Alert.Types.Effect.ReducedService => AlertEffect.ReducedService,
        Alert.Types.Effect.SignificantDelays => AlertEffect.SignificantDelays,
        Alert.Types.Effect.Detour => AlertEffect.Detour,
        Alert.Types.Effect.AdditionalService => AlertEffect.AdditionalService,
        Alert.Types.Effect.ModifiedService => AlertEffect.ModifiedService,
        Alert.Types.Effect.StopMoved => AlertEffect.StopMoved,
        Alert.Types.Effect.OtherEffect => AlertEffect.Other,
        _ => AlertEffect.Unknown,
    };

    /// <summary>Prefers Polish (this is a Warsaw feed), then whatever comes first.</summary>
    private static string? Text(TranslatedString? text)
    {
        if (text is null || text.Translation.Count == 0) return null;
        var pick = text.Translation.FirstOrDefault(t => t.Language.StartsWith("pl", StringComparison.OrdinalIgnoreCase))
            ?? text.Translation[0];
        return Blank(pick.Text);
    }

    private static IReadOnlyList<string> Distinct(IEnumerable<string?> values) =>
        values.Where(v => !string.IsNullOrWhiteSpace(v)).Select(v => v!).Distinct().ToList();

    private static string? Blank(string? s) => string.IsNullOrWhiteSpace(s) ? null : s;

    private static string? FirstNonBlank(params string?[] values) => values.FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
}

public sealed class InvalidFeedException(string message, Exception? inner = null) : Exception(message, inner);
