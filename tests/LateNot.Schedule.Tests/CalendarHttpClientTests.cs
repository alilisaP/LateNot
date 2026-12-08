using System.Net;
using System.Text;
using LateNot.Schedule.Infrastructure.Calendars;
using Microsoft.Extensions.Options;

namespace LateNot.Schedule.Tests;

public class NominatimGeocoderTests
{
    private static NominatimGeocoder Geocoder(StubHandler handler, string countries = "pl", int intervalMs = 0) =>
        new(new HttpClient(handler) { BaseAddress = new Uri("https://nominatim.test/") },
            Options.Create(new GeocodingOptions { CountryCodes = countries, MinIntervalMilliseconds = intervalMs }),
            new NominatimThrottle());

    [Fact]
    public async Task Reads_the_first_hit_and_asks_for_one_result_in_the_configured_country()
    {
        var handler = new StubHandler(_ => Json("""[{"lat":"52.2348","lon":"20.9994","display_name":"x"}]"""));

        var hit = await Geocoder(handler).GeocodeAsync("Twarda 18, Warszawa");

        Assert.Equal(52.2348, hit!.Latitude, 4);
        Assert.Equal(20.9994, hit.Longitude, 4);
        var url = handler.Requests.Single().RequestUri!.AbsoluteUri;
        Assert.Contains("q=Twarda%2018%2C%20Warszawa", url);
        Assert.Contains("limit=1", url);
        Assert.Contains("countrycodes=pl", url);
    }

    [Fact]
    public async Task An_empty_country_list_searches_everywhere()
    {
        var handler = new StubHandler(_ => Json("[]"));

        await Geocoder(handler, countries: "").GeocodeAsync("x");

        Assert.DoesNotContain("countrycodes", handler.Requests.Single().RequestUri!.AbsoluteUri);
    }

    [Fact]
    public async Task No_result_is_null_not_an_error()
        => Assert.Null(await Geocoder(new StubHandler(_ => Json("[]"))).GeocodeAsync("nowhere"));

    [Fact]
    public async Task A_server_error_is_a_geocoding_failure_not_an_unknown_address()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

        await Assert.ThrowsAsync<GeocodingException>(() => Geocoder(handler).GeocodeAsync("x"));
    }

    [Fact]
    public async Task Unparseable_coordinates_count_as_unknown()
        => Assert.Null(await Geocoder(new StubHandler(_ => Json("""[{"lat":"abc","lon":"def"}]"""))).GeocodeAsync("x"));

    [Fact]
    public async Task Search_returns_the_candidates_with_their_names_and_asks_for_that_many()
    {
        var handler = new StubHandler(_ => Json("""
            [{"lat":"52.2348","lon":"20.9994","display_name":"Warsaw IT School, Twarda, Warszawa","name":"Warsaw IT School"},
             {"lat":"52.2300","lon":"21.0000","display_name":"18, Twarda, Warszawa","name":""}]
            """));

        var hits = await Geocoder(handler).SearchAsync("Twarda 18", 5);

        Assert.Equal(2, hits.Count);
        Assert.Equal(new GeocodedPlace("Warsaw IT School, Twarda, Warszawa", "Warsaw IT School", 52.2348, 20.9994), hits[0]);
        Assert.Null(hits[1].Name); // an address, not a named place
        var url = handler.Requests.Single().RequestUri!.AbsoluteUri;
        Assert.Contains("limit=5", url);
        Assert.Contains("countrycodes=pl", url);
        Assert.Contains("q=Twarda%2018", url);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(5, 5)]
    [InlineData(99, 10)] // the geocoder is never asked for more than ten
    public async Task Search_keeps_the_number_of_results_asked_for_within_bounds(int asked, int sent)
    {
        var handler = new StubHandler(_ => Json("[]"));

        await Geocoder(handler).SearchAsync("x", asked);

        Assert.Contains($"limit={sent}", handler.Requests.Single().RequestUri!.AbsoluteUri);
    }

    [Fact]
    public async Task Search_skips_candidates_with_unreadable_coordinates_and_returns_nothing_for_an_unknown_place()
    {
        var mixed = await Geocoder(new StubHandler(_ => Json("""[{"lat":"abc","lon":"1"},{"lat":"52.1","lon":"21.0","display_name":"ok"}]"""))).SearchAsync("x", 5);
        Assert.Equal(["ok"], mixed.Select(h => h.DisplayName));

        Assert.Empty(await Geocoder(new StubHandler(_ => Json("[]"))).SearchAsync("nowhere", 5));
    }

    [Fact]
    public async Task Search_failing_is_a_geocoding_failure()
    {
        var handler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));

        await Assert.ThrowsAsync<GeocodingException>(() => Geocoder(handler).SearchAsync("x", 5));
    }

    [Fact]
    public async Task Geocoding_skips_an_unreadable_first_candidate_for_the_next()
        => Assert.Equal(52.1, (await Geocoder(new StubHandler(_ => Json("""[{"lat":"abc","lon":"1"},{"lat":"52.1","lon":"21.0"}]"""))).GeocodeAsync("x"))!.Latitude);

    [Fact]
    public async Task Requests_are_spaced_out_to_respect_the_usage_policy()
    {
        var handler = new StubHandler(_ => Json("[]"));
        var geocoder = Geocoder(handler, intervalMs: 300);

        var started = DateTime.UtcNow;
        await geocoder.GeocodeAsync("a");
        await geocoder.GeocodeAsync("b");
        await geocoder.GeocodeAsync("c");

        Assert.True(DateTime.UtcNow - started >= TimeSpan.FromMilliseconds(550), "three requests should take at least two intervals");
    }

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
}

public class CalendarFeedFetcherTests
{
    private static readonly Uri Url = new("https://calendar.example.com/ical/SECRET-TOKEN/basic.ics");

    private static CalendarFeedFetcher Fetcher(StubHandler handler) => new(new HttpClient(handler));

    [Fact]
    public async Task Returns_the_feed_text()
    {
        var text = await Fetcher(new StubHandler(_ => Text("BEGIN:VCALENDAR\r\nEND:VCALENDAR"))).FetchAsync(Url);

        Assert.StartsWith("BEGIN:VCALENDAR", text);
    }

    [Fact]
    public async Task Keeps_non_ascii_characters_intact()
    {
        var text = await Fetcher(new StubHandler(_ => Text("SUMMARY:Zajęcia w Łodzi"))).FetchAsync(Url);

        Assert.Equal("SUMMARY:Zajęcia w Łodzi", text);
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task A_bad_status_is_a_fetch_error_without_the_address(HttpStatusCode status)
    {
        var ex = await Assert.ThrowsAsync<CalendarFetchException>(
            () => Fetcher(new StubHandler(_ => new HttpResponseMessage(status))).FetchAsync(Url));

        Assert.Contains(((int)status).ToString(), ex.Message);
        Assert.DoesNotContain("SECRET-TOKEN", ex.ToString());
    }

    [Fact]
    public async Task A_network_failure_is_a_fetch_error_without_the_address()
    {
        var handler = new StubHandler(_ => throw new HttpRequestException($"No such host: {Url}"));

        var ex = await Assert.ThrowsAsync<CalendarFetchException>(() => Fetcher(handler).FetchAsync(Url));

        Assert.DoesNotContain("SECRET-TOKEN", ex.ToString());
    }

    [Fact]
    public async Task A_feed_that_announces_a_huge_size_is_refused()
    {
        var response = Text("x");
        response.Content.Headers.ContentLength = CalendarFeedFetcher.MaxBytes + 1;

        await Assert.ThrowsAsync<CalendarFetchException>(() => Fetcher(new StubHandler(_ => response)).FetchAsync(Url));
    }

    [Fact]
    public async Task A_feed_that_turns_out_huge_while_downloading_is_refused()
    {
        var big = new ByteArrayContent(new byte[CalendarFeedFetcher.MaxBytes + 10]);   // no declared length is fine: it is counted

        await Assert.ThrowsAsync<CalendarFetchException>(
            () => Fetcher(new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = big })).FetchAsync(Url));
    }

    private static HttpResponseMessage Text(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "text/calendar") };
}

internal sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    public List<HttpRequestMessage> Requests { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
    {
        Requests.Add(request);
        return Task.FromResult(respond(request));
    }
}
