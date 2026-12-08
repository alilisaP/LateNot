using LateNot.Notifications.Features.Telegram;
using Telegram.Bot;
using Telegram.Bot.Args;
using Telegram.Bot.Exceptions;
using Telegram.Bot.Requests;
using Telegram.Bot.Requests.Abstractions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.ReplyMarkups;

namespace LateNot.Notifications.Tests;

public class BotReplySenderTests
{
    private readonly RecordingBot _bot = new();

    private BotReplySender Sender() => new(_bot);

    [Fact]
    public void Only_the_reply_to_here_gets_the_location_button()
    {
        Assert.IsType<ReplyKeyboardMarkup>(BotReplySender.MarkupFor(BotCommandHandler.ShareLocationPrompt));
        Assert.Null(BotReplySender.MarkupFor("Commands: /today"));
        Assert.Null(BotReplySender.MarkupFor("Nothing left today."));
    }

    [Fact]
    public async Task The_here_keyboard_is_one_button_that_requests_the_location_and_hides_itself()
    {
        await Sender().SendAsync(4242, BotCommandHandler.ShareLocationPrompt, BotReplySender.MarkupFor(BotCommandHandler.ShareLocationPrompt), default);

        var message = Assert.Single(_bot.Messages);
        var keyboard = Assert.IsType<ReplyKeyboardMarkup>(message.ReplyMarkup);
        var button = Assert.Single(Assert.Single(keyboard.Keyboard));
        Assert.True(button.RequestLocation);
        Assert.Equal("Share my location", button.Text);
        Assert.True(keyboard.OneTimeKeyboard);
        Assert.True(keyboard.ResizeKeyboard);
        Assert.Equal(4242L, message.ChatId?.Identifier);
    }

    [Fact]
    public async Task The_reply_to_a_shared_location_removes_the_keyboard()
    {
        await Sender().SendAsync(4242, "From your location: Lecture", BotReplySender.AfterLocation(), default);

        Assert.IsType<ReplyKeyboardRemove>(Assert.Single(_bot.Messages).ReplyMarkup);
    }

    [Fact]
    public async Task A_short_reply_is_one_message_without_a_keyboard()
    {
        await Sender().SendAsync(1, "Nothing left today.", null, default);

        var message = Assert.Single(_bot.Messages);
        Assert.Equal("Nothing left today.", message.Text);
        Assert.Null(message.ReplyMarkup);
    }

    [Fact]
    public async Task A_long_reply_goes_out_in_parts_in_order_and_the_keyboard_comes_with_the_last()
    {
        var text = string.Join("\n\n", Enumerable.Range(1, 4).Select(i => $"[{i}] " + new string('x', 1800)));

        await Sender().SendAsync(1, text, BotReplySender.AfterLocation(), default);

        // Two paragraphs fit in one part (about 3600 characters), so four make two parts.
        Assert.Equal(2, _bot.Messages.Count);
        Assert.All(_bot.Messages, m => Assert.InRange(m.Text.Length, 1, 4096));
        Assert.StartsWith("[1]", _bot.Messages[0].Text);
        Assert.Contains("[2]", _bot.Messages[0].Text);
        Assert.StartsWith("[3]", _bot.Messages[1].Text);
        Assert.Contains("[4]", _bot.Messages[1].Text);
        Assert.Null(_bot.Messages[0].ReplyMarkup);
        Assert.IsType<ReplyKeyboardRemove>(_bot.Messages[^1].ReplyMarkup);
    }

    private sealed class RecordingBot : ITelegramBotClient
    {
        public List<SendMessageRequest> Messages { get; } = [];

        public Task<TResponse> SendRequest<TResponse>(IRequest<TResponse> request, CancellationToken cancellationToken = default)
        {
            if (request is SendMessageRequest message) Messages.Add(message);
            return Task.FromResult(Activator.CreateInstance<TResponse>());
        }

        public bool LocalBotServer => false;
        public long BotId => 1;
        public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(100);
        public IExceptionParser ExceptionsParser { get; set; } = null!;
        public event Telegram.Bot.AsyncEventHandler<ApiRequestEventArgs>? OnMakingApiRequest { add { } remove { } }
        public event Telegram.Bot.AsyncEventHandler<ApiResponseEventArgs>? OnApiResponseReceived { add { } remove { } }
        public Task DownloadFile(string filePath, Stream destination, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task DownloadFile(TGFile file, Stream destination, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<bool> TestApi(CancellationToken cancellationToken = default) => Task.FromResult(true);
    }
}
