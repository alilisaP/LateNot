using System.Net;
using System.Net.Http.Json;
using System.Text.Json;

namespace LateNot.Integration.Tests;

public class LiveStatusApiTests(LateNotApiFactory factory) : IClassFixture<LateNotApiFactory>
{
    [Fact]
    public async Task Status_works_before_anything_was_polled_and_carries_the_attribution()
    {
        var response = await factory.CreateClientFor(Guid.NewGuid()).GetAsync("/live/status");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(0, body.GetProperty("vehicles").GetInt32());
        Assert.Equal(0, body.GetProperty("alerts").GetInt32());
        Assert.Equal(0, body.GetProperty("positionsHealth").GetProperty("consecutiveFailures").GetInt32());
        Assert.Contains("Miasto Stołeczne Warszawa", body.GetProperty("attribution").GetString());
    }
}
