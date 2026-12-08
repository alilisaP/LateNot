using Google.Protobuf;
using LateNot.Live.Domain;
using LateNot.Live.Infrastructure.Feeds;
using NodaTime;
using TransitRealtime;

namespace LateNot.Live.Tests;

public class GtfsRealtimeParserTests
{
    private static byte[] Feed(ulong? timestamp, params FeedEntity[] entities)
    {
        var feed = new FeedMessage { Header = new FeedHeader { GtfsRealtimeVersion = "2.0" } };
        if (timestamp is { } t) feed.Header.Timestamp = t;
        feed.Entity.AddRange(entities);
        return feed.ToByteArray();
    }

    private static FeedEntity Vehicle(string entityId, string? vehicleId, double lat, double lon,
        ulong? timestamp = 1_000, string? trip = "T1", string? route = "17", string? label = "17/01")
    {
        var v = new TransitRealtime.VehiclePosition
        {
            Position = new Position { Latitude = (float)lat, Longitude = (float)lon },
            Trip = new TripDescriptor { TripId = trip ?? "", RouteId = route ?? "" },
            Vehicle = new VehicleDescriptor { Id = vehicleId ?? "", Label = label ?? "" },
        };
        if (timestamp is { } t) v.Timestamp = t;
        return new FeedEntity { Id = entityId, Vehicle = v };
    }

    [Fact]
    public void Parses_a_vehicle()
    {
        var snapshot = GtfsRealtimeParser.ParsePositions(Feed(2_000, Vehicle("e1", "v1", 52.2, 21.0)));

        Assert.Equal(Instant.FromUnixTimeSeconds(2_000), snapshot.FeedTime);
        var p = Assert.Single(snapshot.Positions);
        Assert.Equal("v1", p.VehicleId);
        Assert.Equal("T1", p.TripId);
        Assert.Equal("17", p.RouteId);
        Assert.Equal("17/01", p.Label);
        Assert.Equal(Instant.FromUnixTimeSeconds(1_000), p.Timestamp);
        Assert.Equal(52.2, p.Latitude, 4);
        Assert.Equal(21.0, p.Longitude, 4);
    }

    [Fact]
    public void A_vehicle_without_its_own_timestamp_gets_the_feed_time()
    {
        var snapshot = GtfsRealtimeParser.ParsePositions(Feed(2_000, Vehicle("e1", "v1", 52.2, 21.0, timestamp: null)));
        Assert.Equal(Instant.FromUnixTimeSeconds(2_000), Assert.Single(snapshot.Positions).Timestamp);
    }

    [Fact]
    public void Falls_back_to_label_then_entity_id_for_the_vehicle_id()
    {
        var snapshot = GtfsRealtimeParser.ParsePositions(Feed(1,
            Vehicle("e1", null, 52.2, 21.0, label: "L1"),
            Vehicle("e2", null, 52.2, 21.0, label: null)));

        Assert.Equal(["L1", "e2"], snapshot.Positions.Select(p => p.VehicleId));
    }

    [Fact]
    public void Blank_trip_and_route_become_null()
    {
        var snapshot = GtfsRealtimeParser.ParsePositions(Feed(1, Vehicle("e1", "v1", 52.2, 21.0, trip: null, route: null)));
        var p = Assert.Single(snapshot.Positions);
        Assert.Null(p.TripId);
        Assert.Null(p.RouteId);
    }

    [Fact]
    public void Skips_entities_without_a_position()
    {
        var noPosition = new FeedEntity { Id = "e1", Vehicle = new TransitRealtime.VehiclePosition { Vehicle = new VehicleDescriptor { Id = "v1" } } };
        var alertOnly = new FeedEntity { Id = "e2", Alert = new Alert() };

        var snapshot = GtfsRealtimeParser.ParsePositions(Feed(1, noPosition, alertOnly, Vehicle("e3", "v3", 52.2, 21.0)));

        Assert.Equal("v3", Assert.Single(snapshot.Positions).VehicleId);
    }

    [Fact]
    public void Missing_feed_timestamp_is_the_epoch()
    {
        var snapshot = GtfsRealtimeParser.ParsePositions(Feed(null));
        Assert.Equal(Instant.FromUnixTimeSeconds(0), snapshot.FeedTime);
        Assert.Empty(snapshot.Positions);
    }

    [Fact]
    public void Garbage_is_an_invalid_feed()
    {
        Assert.Throws<InvalidFeedException>(() => GtfsRealtimeParser.ParsePositions("<html>nope</html>"u8));
        Assert.Throws<InvalidFeedException>(() => GtfsRealtimeParser.ParseAlerts("<html>nope</html>"u8));
    }

    private static FeedEntity AlertEntity(string id, Action<Alert> configure)
    {
        var alert = new Alert();
        configure(alert);
        return new FeedEntity { Id = id, Alert = alert };
    }

    private static TranslatedString Text(params (string Language, string Text)[] translations)
    {
        var s = new TranslatedString();
        foreach (var (language, text) in translations)
            s.Translation.Add(new TranslatedString.Types.Translation { Language = language, Text = text });
        return s;
    }

    [Fact]
    public void Parses_an_alert_preferring_polish_text()
    {
        var entity = AlertEntity("a1", a =>
        {
            a.Effect = Alert.Types.Effect.Detour;
            a.HeaderText = Text(("en", "Detour"), ("pl", "Objazd"));
            a.DescriptionText = Text(("en", "Tram 17 is diverted"));
            a.InformedEntity.Add(new EntitySelector { RouteId = "17" });
            a.InformedEntity.Add(new EntitySelector { RouteId = "17", StopId = "s1" });
            a.InformedEntity.Add(new EntitySelector { Trip = new TripDescriptor { TripId = "T9" } });
        });

        var alert = Assert.Single(GtfsRealtimeParser.ParseAlerts(Feed(5, entity)).Alerts);

        Assert.Equal("a1", alert.Id);
        Assert.Equal(AlertEffect.Detour, alert.Effect);
        Assert.Equal("Objazd", alert.Header);
        Assert.Equal("Tram 17 is diverted", alert.Description);
        Assert.Equal(["17"], alert.RouteIds);
        Assert.Equal(["s1"], alert.StopIds);
        Assert.Equal(["T9"], alert.TripIds);
    }

    [Fact]
    public void Uses_impact_period_and_falls_back_to_active_period()
    {
        var impact = AlertEntity("a1", a => a.ImpactPeriod.Add(new TimeRange { Start = 100, End = 200 }));
#pragma warning disable CS0612
        var active = AlertEntity("a2", a => a.ActivePeriod.Add(new TimeRange { Start = 300 }));
#pragma warning restore CS0612

        var alerts = GtfsRealtimeParser.ParseAlerts(Feed(5, impact, active)).Alerts;

        Assert.Equal(new AlertPeriod(Instant.FromUnixTimeSeconds(100), Instant.FromUnixTimeSeconds(200)), Assert.Single(alerts[0].ActivePeriods));
        Assert.Equal(new AlertPeriod(Instant.FromUnixTimeSeconds(300), null), Assert.Single(alerts[1].ActivePeriods));
    }

    [Fact]
    public void Alert_is_active_inside_its_periods_and_when_it_has_none()
    {
        var at = Instant.FromUnixTimeSeconds(150);
        ServiceAlert Make(params AlertPeriod[] periods) =>
            new("a", AlertEffect.Detour, "h", null, periods, [], [], []);

        Assert.True(Make().IsActiveAt(at));
        Assert.True(Make(new AlertPeriod(Instant.FromUnixTimeSeconds(100), Instant.FromUnixTimeSeconds(200))).IsActiveAt(at));
        Assert.True(Make(new AlertPeriod(null, null)).IsActiveAt(at));
        Assert.False(Make(new AlertPeriod(Instant.FromUnixTimeSeconds(200), null)).IsActiveAt(at));
        Assert.False(Make(new AlertPeriod(null, Instant.FromUnixTimeSeconds(150))).IsActiveAt(at));
    }

    [Fact]
    public void Alert_affects_matching_routes_stops_or_trips()
    {
        var alert = new ServiceAlert("a", AlertEffect.Detour, "h", null, [], ["17"], ["s1"], ["T9"]);
        var none = new HashSet<string>();

        Assert.True(alert.Affects(new HashSet<string> { "17" }, none, none));
        Assert.True(alert.Affects(none, new HashSet<string> { "s1" }, none));
        Assert.True(alert.Affects(none, none, new HashSet<string> { "T9" }));
        Assert.False(alert.Affects(new HashSet<string> { "33" }, none, none));
    }

    [Fact]
    public void Real_vehicle_snapshot_parses_to_plausible_positions()
    {
        var snapshot = GtfsRealtimeParser.ParsePositions(File.ReadAllBytes(Path.Combine("Fixtures", "vehicles.pb")));

        Assert.NotEmpty(snapshot.Positions);
        Assert.True(snapshot.FeedTime > Instant.FromUnixTimeSeconds(1_700_000_000));
        Assert.All(snapshot.Positions, p =>
        {
            Assert.False(string.IsNullOrWhiteSpace(p.VehicleId));
            Assert.InRange(p.Latitude, 51.5, 53.0);
            Assert.InRange(p.Longitude, 20.0, 22.0);
        });
    }

    [Fact]
    public void Real_alert_snapshot_parses()
    {
        var snapshot = GtfsRealtimeParser.ParseAlerts(File.ReadAllBytes(Path.Combine("Fixtures", "alerts.pb")));

        Assert.True(snapshot.FeedTime > Instant.FromUnixTimeSeconds(1_700_000_000));
        Assert.All(snapshot.Alerts, a => Assert.False(string.IsNullOrWhiteSpace(a.Id)));
    }
}
