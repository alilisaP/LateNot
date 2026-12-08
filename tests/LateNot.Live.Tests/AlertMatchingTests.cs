using LateNot.Live.Domain;
using LateNot.Live.Features.Polling;
using LateNot.Live.Features.Trips;
using NodaTime;

namespace LateNot.Live.Tests;

public class AlertMatchingTests
{
    private static readonly Instant T = Instant.FromUtc(2026, 12, 9, 7, 0);

    private static ServiceAlert Alert(string id, string[] routes, params AlertPeriod[] periods) =>
        new(id, AlertEffect.Other, $"Header {id}", "Long text", periods, routes, [], []);

    private static IReadOnlyList<string> Hit(IEnumerable<ServiceAlert> alerts, string[] lines, Instant? from = null, Instant? to = null)
        => AlertMatcher.ForLines(alerts, lines, from ?? T, to ?? T + Duration.FromHours(1)).Select(m => m.Alert.Id).ToList();

    [Fact]
    public void Matches_alerts_that_name_one_of_the_lines()
    {
        var alerts = new[] { Alert("a", ["127", "129"]), Alert("b", ["181"]), Alert("c", ["33", "17"]) };

        Assert.Equal(["a", "c"], Hit(alerts, ["129", "17"]));
    }

    [Fact]
    public void Reports_only_the_requested_lines_each_alert_names()
    {
        var match = AlertMatcher.ForLines([Alert("a", ["127", "129", "228"])], ["129", "228", "999"], T, T).Single();

        Assert.Equal(["129", "228"], match.Lines);
    }

    [Fact]
    public void Line_ids_are_compared_ignoring_case()
        => Assert.Equal(["a"], Hit([Alert("a", ["L21"])], ["l21"]));

    [Theory]
    [InlineData]
    [InlineData("")]
    [InlineData("", " ")]
    public void No_real_lines_means_no_alerts(params string[] lines)
        => Assert.Empty(Hit([Alert("a", ["17"])], lines));

    [Fact]
    public void An_alert_without_a_period_applies_always()
        => Assert.Equal(["a"], Hit([Alert("a", ["17"])], ["17"]));

    [Fact]
    public void An_alert_applies_if_its_period_overlaps_the_journey()
    {
        var starts = new AlertPeriod(T + Duration.FromMinutes(30), T + Duration.FromHours(5));
        Assert.Equal(["a"], Hit([Alert("a", ["17"], starts)], ["17"])); // begins during the journey
    }

    [Fact]
    public void An_alert_that_ends_before_or_starts_after_the_journey_does_not_apply()
    {
        var over = new AlertPeriod(T - Duration.FromHours(5), T);
        var later = new AlertPeriod(T + Duration.FromHours(2), null);

        Assert.Empty(Hit([Alert("over", ["17"], over), Alert("later", ["17"], later)], ["17"]));
    }

    [Fact]
    public void An_open_ended_period_applies_from_its_start_on()
        => Assert.Equal(["a"], Hit([Alert("a", ["17"], new AlertPeriod(T - Duration.FromDays(2), null))], ["17"]));

    [Fact]
    public void Several_periods_any_of_which_may_apply()
    {
        var alert = Alert("a", ["17"],
            new AlertPeriod(T - Duration.FromDays(3), T - Duration.FromDays(2)),
            new AlertPeriod(T, T + Duration.FromHours(2)));

        Assert.Equal(["a"], Hit([alert], ["17"]));
    }
}

public class LiveAlertsProviderTests
{
    private static readonly Instant T = Instant.FromUtc(2026, 12, 9, 7, 0);

    private static LiveAlerts With(params ServiceAlert[] alerts)
    {
        var state = new LiveState();
        state.SetAlerts(new AlertsView(T, T, alerts), T);
        return new LiveAlerts(state);
    }

    [Fact]
    public void Nothing_before_the_first_poll()
        => Assert.Empty(new LiveAlerts(new LiveState()).GetAlertsForLines(["17"], T, T));

    [Fact]
    public void Maps_the_alert_to_the_contract()
    {
        var provider = With(new ServiceAlert("a1", AlertEffect.Detour, " Objazd ", "Text", [], ["17", "33"], [], []));

        var alert = Assert.Single(provider.GetAlertsForLines(["33"], T, T));

        Assert.Equal("a1", alert.Id);
        Assert.Equal("Objazd", alert.Header);
        Assert.Equal("Text", alert.Description);
        Assert.Equal(["33"], alert.Lines);
        Assert.Equal("Detour", alert.Effect);
    }

    [Fact]
    public void A_missing_title_falls_back_to_the_first_line_of_the_text()
    {
        var provider = With(new ServiceAlert("a1", AlertEffect.Other, "", "\n  First line  \nSecond", [], ["17"], [], []));
        Assert.Equal("First line", provider.GetAlertsForLines(["17"], T, T).Single().Header);
    }

    [Fact]
    public void Without_any_text_the_title_is_generic()
    {
        var provider = With(new ServiceAlert("a1", AlertEffect.Other, "", null, [], ["17"], [], []));
        Assert.Equal("Service change", provider.GetAlertsForLines(["17"], T, T).Single().Header);
    }

    [Fact]
    public void Alerts_on_other_lines_are_left_out()
        => Assert.Empty(With(new ServiceAlert("a1", AlertEffect.Other, "h", null, [], ["181"], [], [])).GetAlertsForLines(["17"], T, T));
}
