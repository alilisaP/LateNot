using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Types.Enums;

namespace LateNot.Notifications.Features.Telegram;

/// <summary>Long polling (no public URL needed in development): fetch updates, hand each message to <see cref="BotCommandHandler"/>.</summary>
internal sealed class TelegramBotService(
    ITelegramBotClient bot, IServiceScopeFactory scopes, ILogger<TelegramBotService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            // Long polling and webhooks are mutually exclusive.
            await bot.DeleteWebhook(cancellationToken: stoppingToken);
            var me = await bot.GetMe(stoppingToken);
            logger.LogInformation("Telegram bot @{Username} is polling for updates", me.Username);
        }
        catch (Exception e) when (!stoppingToken.IsCancellationRequested)
        {
            logger.LogError(e, "Could not start the Telegram bot (check Telegram:BotToken). Bot disabled.");
            return;
        }

        var offset = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var updates = await bot.GetUpdates(offset, timeout: 30, allowedUpdates: [UpdateType.Message], cancellationToken: stoppingToken);
                foreach (var update in updates)
                {
                    offset = update.Id + 1;
                    if (update.Message is { Location: { } location } shared)
                        await ReplyToLocationAsync(shared.Chat.Id, location.Latitude, location.Longitude, stoppingToken);
                    else if (update.Message is { Text: { } text } message)
                        await ReplyAsync(message.Chat.Id, text, stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception e)
            {
                logger.LogWarning(e, "Telegram polling failed; retrying in 5 s");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private async Task ReplyAsync(long chatId, string text, CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var reply = await scope.ServiceProvider.GetRequiredService<BotCommandHandler>().HandleAsync(chatId, text, ct);
            if (reply is null) return;

            await new BotReplySender(bot).SendAsync(chatId, reply, BotReplySender.MarkupFor(reply), ct);
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            logger.LogError(e, "Failed to handle a Telegram message"); // never log the message text: it may be a link code
        }
    }

    private async Task ReplyToLocationAsync(long chatId, double latitude, double longitude, CancellationToken ct)
    {
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            var reply = await scope.ServiceProvider.GetRequiredService<BotCommandHandler>().HandleLocationAsync(chatId, latitude, longitude, ct);
            if (reply is not null) await new BotReplySender(bot).SendAsync(chatId, reply, BotReplySender.AfterLocation(), ct);
        }
        catch (Exception e) when (!ct.IsCancellationRequested)
        {
            logger.LogError(e, "Failed to handle a shared location"); // never log the coordinates
        }
    }
}
