using System.Net;
using System.Net.Http.Json;
using LateNot.Notifications.Features.Telegram;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace LateNot.Integration.Tests;

/// <summary>Whether Telegram is linked, linking with one tap on the phone, and unlinking.</summary>
public class TelegramStatusApiTests : IClassFixture<LateNotApiFactory>
{
    private readonly LateNotApiFactory _base;
    private readonly FakeBot _bot = new();
    private readonly WebApplicationFactory<Program> _factory;

    public TelegramStatusApiTests(LateNotApiFactory factory)
    {
        _base = factory;
        _factory = factory.WithWebHostBuilder(b => b.ConfigureTestServices(s =>
        {
            s.RemoveAll<IBotIdentity>();
            s.AddSingleton<IBotIdentity>(_bot);
        }));
    }

    private (Guid User, HttpClient Client) NewUser()
    {
        var user = Guid.NewGuid();
        var client = _factory.CreateClient();
        client.DefaultRequestHeaders.Add(LateNotApiFactory.UserHeader, user.ToString());
        return (user, client);
    }

    /// <summary>The bot receives a message from a chat, as the polling service would hand it over.</summary>
    private async Task<string?> Message(Guid user, long chatId, string text)
    {
        string? reply = null;
        await _base.RunAsUserAsync(user, async _ =>
        {
            await using var scope = _factory.Services.CreateAsyncScope();
            AmbientUser.Current.Value = user;
            reply = await scope.ServiceProvider.GetRequiredService<BotCommandHandler>().HandleAsync(chatId, text);
        });
        return reply;
    }

    private static async Task<TelegramStatusResponse> Status(HttpClient client) =>
        (await client.GetFromJsonAsync<TelegramStatusResponse>("/notifications/telegram"))!;

    [Fact]
    public async Task A_new_user_is_not_linked_and_the_bot_is_reported()
    {
        _bot.Configured = true;
        _bot.Username = "latenot_bot";

        var status = await Status(NewUser().Client);

        Assert.Equal(new TelegramStatusResponse(true, "latenot_bot", false, null), status);
    }

    [Fact]
    public async Task Without_a_bot_token_the_status_says_nothing_can_be_linked()
    {
        _bot.Configured = false;
        _bot.Username = "ignored";

        var status = await Status(NewUser().Client);

        Assert.False(status.BotConfigured);
        Assert.Null(status.BotUsername);
        Assert.False(status.Linked);
    }

    [Fact]
    public async Task Linking_gives_a_link_that_opens_the_bot_with_the_code_filled_in()
    {
        _bot.Configured = true;
        _bot.Username = "latenot_bot";
        var (_, client) = NewUser();

        var link = (await (await client.PostAsync("/notifications/telegram/link", null)).Content.ReadFromJsonAsync<LinkCodeResponse>())!;

        Assert.Equal($"https://t.me/latenot_bot?start={link.Code}", link.DeepLink);
        Assert.Equal($"/start {link.Code}", link.SendToBot);
    }

    [Fact]
    public async Task Without_a_known_bot_name_only_the_manual_instruction_is_given()
    {
        _bot.Configured = true;
        _bot.Username = null; // Telegram could not be reached for the name
        var (_, client) = NewUser();

        var link = (await (await client.PostAsync("/notifications/telegram/link", null)).Content.ReadFromJsonAsync<LinkCodeResponse>())!;

        Assert.Null(link.DeepLink);
        Assert.StartsWith("/start ", link.SendToBot);
    }

    [Fact]
    public async Task After_the_code_is_sent_to_the_bot_the_status_says_linked_and_since_when()
    {
        _bot.Configured = true;
        _bot.Username = "latenot_bot";
        var (user, client) = NewUser();
        var link = (await (await client.PostAsync("/notifications/telegram/link", null)).Content.ReadFromJsonAsync<LinkCodeResponse>())!;
        Assert.False((await Status(client)).Linked); // a code alone does not link

        var reply = await Message(user, 4242, $"/start {link.Code}");

        Assert.StartsWith("Linked.", reply);
        var status = await Status(client);
        Assert.True(status.Linked);
        Assert.InRange(status.LinkedAt!.Value, DateTimeOffset.UtcNow.AddMinutes(-1), DateTimeOffset.UtcNow.AddMinutes(1));
    }

    [Fact]
    public async Task Unlinking_stops_the_bot_answering_that_chat_until_it_is_linked_again()
    {
        _bot.Configured = true;
        var (user, client) = NewUser();
        var link = (await (await client.PostAsync("/notifications/telegram/link", null)).Content.ReadFromJsonAsync<LinkCodeResponse>())!;
        await Message(user, 4242, $"/start {link.Code}");
        Assert.NotNull(await Message(user, 4242, "/today")); // linked: it answers

        var response = await client.DeleteAsync("/notifications/telegram");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.False((await Status(client)).Linked);
        Assert.Null(await Message(user, 4242, "/today")); // unlinked: silence
        Assert.Null(await Message(user, 4242, "/next"));
    }

    [Fact]
    public async Task Unlinking_when_nothing_is_linked_is_harmless()
    {
        var (_, client) = NewUser();

        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync("/notifications/telegram")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.DeleteAsync("/notifications/telegram")).StatusCode);
    }

    [Fact]
    public async Task One_users_link_is_not_another_users()
    {
        _bot.Configured = true;
        var (owner, ownerClient) = NewUser();
        var link = (await (await ownerClient.PostAsync("/notifications/telegram/link", null)).Content.ReadFromJsonAsync<LinkCodeResponse>())!;
        await Message(owner, 4242, $"/start {link.Code}");
        var (_, stranger) = NewUser();

        Assert.True((await Status(ownerClient)).Linked);
        Assert.False((await Status(stranger)).Linked);
        await stranger.DeleteAsync("/notifications/telegram"); // cannot unlink someone else's chat
        Assert.True((await Status(ownerClient)).Linked);
    }

    private sealed class FakeBot : IBotIdentity
    {
        public bool Configured { get; set; }
        public string? Username { get; set; }

        public Task<string?> UsernameAsync(CancellationToken ct = default) => Task.FromResult(Username);
    }
}
