using System.Net;
using System.Net.Http.Json;
using LateNot.Schedule.Features;
using LateNot.Schedule.Features.AddPlace;
using LateNot.Schedule.Features.Settings;

namespace LateNot.Integration.Tests;

public class SettingsApiTests(LateNotApiFactory factory) : IClassFixture<LateNotApiFactory>
{
    [Fact]
    public async Task New_user_gets_defaults_without_a_row_being_required()
    {
        var client = factory.CreateClientFor(Guid.NewGuid());

        var settings = await client.GetFromJsonAsync<SettingsResponse>("/settings");

        Assert.Null(settings!.DefaultOriginPlaceId);
        Assert.Equal(5, settings.BufferMinutes);
    }

    [Fact]
    public async Task Saved_settings_are_returned_and_can_be_updated()
    {
        var client = factory.CreateClientFor(Guid.NewGuid());
        var home = await CreatePlace(client, "Home");
        var work = await CreatePlace(client, "Work");

        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/settings", new SettingsRequest(home.Id, 10))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.PutAsJsonAsync("/settings", new SettingsRequest(work.Id, 3))).StatusCode);

        var settings = await client.GetFromJsonAsync<SettingsResponse>("/settings");
        Assert.Equal(work.Id, settings!.DefaultOriginPlaceId);
        Assert.Equal(3, settings.BufferMinutes);
    }

    [Fact]
    public async Task Unknown_origin_place_is_rejected()
    {
        var client = factory.CreateClientFor(Guid.NewGuid());

        var response = await client.PutAsJsonAsync("/settings", new SettingsRequest(Guid.NewGuid(), 5));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Out_of_range_buffer_is_rejected()
    {
        var client = factory.CreateClientFor(Guid.NewGuid());

        var response = await client.PutAsJsonAsync("/settings", new SettingsRequest(null, 500));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task User_cannot_use_another_users_place_as_origin_and_settings_are_private()
    {
        var alice = factory.CreateClientFor(Guid.NewGuid());
        var bob = factory.CreateClientFor(Guid.NewGuid());
        var alicesHome = await CreatePlace(alice, "Alice's home");
        await alice.PutAsJsonAsync("/settings", new SettingsRequest(alicesHome.Id, 12));

        var stolen = await bob.PutAsJsonAsync("/settings", new SettingsRequest(alicesHome.Id, 5));
        var bobsView = await bob.GetFromJsonAsync<SettingsResponse>("/settings");

        Assert.Equal(HttpStatusCode.BadRequest, stolen.StatusCode);
        Assert.Null(bobsView!.DefaultOriginPlaceId);
        Assert.Equal(5, bobsView.BufferMinutes);
    }

    [Fact]
    public async Task Malformed_json_returns_400_not_500()
    {
        var client = factory.CreateClientFor(Guid.NewGuid());
        var body = new StringContent(
            "{\"defaultOriginPlaceId\":\"\",\"bufferMinutes\":5}", System.Text.Encoding.UTF8, "application/json");

        var response = await client.PutAsync("/settings", body);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    private static async Task<PlaceResponse> CreatePlace(HttpClient client, string name)
    {
        var response = await client.PostAsJsonAsync("/places", new AddPlaceRequest(name, 52.22, 21.01, null));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.Content.ReadFromJsonAsync<PlaceResponse>())!;
    }
}
