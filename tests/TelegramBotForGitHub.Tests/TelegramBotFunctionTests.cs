using System.Net;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using TelegramBotForGitHub.Functions;
using TelegramBotForGitHub.Services.Interfaces;
using TelegramBotForGitHub.Tests.TestSupport;

namespace TelegramBotForGitHub.Tests;

public sealed class TelegramBotFunctionTests
{
    private const string Url = "https://bot.example/api/webhook/telegram";
    private const string ValidSecret = "test-telegram-secret-0123456789abcdef";

    private readonly Mock<ITelegramService> _telegramService = new();
    private readonly Mock<IHostApplicationLifetime> _lifetime = new();
    private Message? _handled;

    public TelegramBotFunctionTests() =>
        _telegramService.Setup(s => s.HandleUpdateAsync(It.IsAny<Message>(), It.IsAny<CancellationToken>()))
            .Callback((Message message, CancellationToken _) => _handled = message)
            .Returns(Task.CompletedTask);

    [Fact]
    public async Task Run_WithTextMessage_MapsSnakeCaseFields()
    {
        // Arrange
        const string body = """
            {
              "update_id": 700,
              "message": {
                "message_id": 42,
                "date": 1766650000,
                "from": { "id": 5, "is_bot": false, "first_name": "Bohdan", "language_code": "uk" },
                "chat": { "id": -100, "type": "supergroup", "title": "Team" },
                "text": "/start",
                "entities": [ { "offset": 0, "length": 6, "type": "bot_command" } ]
              }
            }
            """;

        // Act
        var response = await RunAsync(body);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(_handled);
        Assert.Equal(42, _handled.Id);
        Assert.Equal("Bohdan", _handled.From?.FirstName);
        Assert.Equal(ChatType.Supergroup, _handled.Chat.Type);
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1766650000).UtcDateTime, _handled.Date);
        Assert.Equal(MessageEntityType.BotCommand, Assert.Single(_handled.Entities!).Type);
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{ not json")]
    [InlineData("""{"update_id":1,"edited_message":{"message_id":1,"date":1766650000,"chat":{"id":1,"type":"private"},"text":"/start"}}""")]
    public async Task Run_WithNothingToHandle_StillAnswersOk(string body)
    {
        // Act
        var response = await RunAsync(body);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(_handled);
    }

    [Fact]
    public async Task Run_WhenHandlingFails_StillAnswersOk()
    {
        // Arrange
        _telegramService.Setup(s => s.HandleUpdateAsync(It.IsAny<Message>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException());

        // Act
        var response = await RunAsync(
            """{"update_id":1,"message":{"message_id":1,"date":1766650000,"chat":{"id":1,"type":"private"},"text":"/start"}}""");

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task Run_WithTextMessage_StopsOnlyWithTheApplication()
    {
        // Arrange
        using var stopping = new CancellationTokenSource();
        _lifetime.Setup(l => l.ApplicationStopping).Returns(stopping.Token);

        // Act
        await RunAsync(
            """{"update_id":1,"message":{"message_id":1,"date":1766650000,"chat":{"id":1,"type":"private"},"text":"/start"}}""");

        // Assert
        _telegramService.Verify(s => s.HandleUpdateAsync(It.IsAny<Message>(), stopping.Token));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("wrong")]
    [InlineData("TEST-TELEGRAM-SECRET-0123456789ABCDEF")]
    public async Task Run_WithoutValidSecret_RejectsTheUpdate(string? secret)
    {
        // Act
        var response = await RunAsync(
            """{"update_id":1,"message":{"message_id":1,"date":1766650000,"chat":{"id":1,"type":"private"},"text":"/start"}}""",
            secret);

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Null(_handled);
    }

    private async Task<FakeHttpResponseData> RunAsync(string body, string? secret = ValidSecret)
    {
        var request = new FakeHttpRequestData("POST", Url, body);
        if (secret is not null)
        {
            request.Headers.Add("X-Telegram-Bot-Api-Secret-Token", secret);
        }

        var function = new TelegramBotFunction(_telegramService.Object, NullLogger<TelegramBotFunction>.Instance, _lifetime.Object, TestOptions.Telegram);
        return (FakeHttpResponseData)await function.Run(request);
    }
}
