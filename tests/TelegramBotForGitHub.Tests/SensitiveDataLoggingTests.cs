using System.Net;
using Microsoft.Extensions.Hosting;
using Moq;
using Telegram.Bot;
using Telegram.Bot.Requests.Abstractions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using TelegramBotForGitHub.Commands.Core;
using TelegramBotForGitHub.Commands.GitHubCommands;
using TelegramBotForGitHub.Functions;
using TelegramBotForGitHub.Models;
using TelegramBotForGitHub.Services;
using TelegramBotForGitHub.Services.Interfaces;
using TelegramBotForGitHub.Tests.TestSupport;

namespace TelegramBotForGitHub.Tests;

public sealed class SensitiveDataLoggingTests
{
    private const string AccessToken = "ghu_secret-access-token";
    private const string RefreshToken = "ghr_secret-refresh-token";
    private const string State = "one-time-state";
    private const string PrivateText = "/unknown my private words";

    [Fact]
    public async Task ExchangeCodeForTokenAsync_WithValidCode_LogsNoCredentials()
    {
        // Arrange
        var logger = new RecordingLogger<GitHubAuthService>();
        var service = CreateAuthService(
            logger,
            $$"""{"access_token":"{{AccessToken}}","refresh_token":"{{RefreshToken}}","token_type":"bearer","scope":""}""");

        // Act
        var token = await service.ExchangeCodeForTokenAsync("one-time-code", State, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(AccessToken, token?.AccessToken);
        AssertContainsNone(logger.Output, AccessToken, RefreshToken, State, "one-time-code");
    }

    [Fact]
    public async Task ExchangeCodeForTokenAsync_WithoutAccessTokenInResponse_LogsOnlyTheErrorCode()
    {
        // Arrange
        var logger = new RecordingLogger<GitHubAuthService>();
        var service = CreateAuthService(
            logger,
            $$"""{"error":"bad_verification_code","refresh_token":"{{RefreshToken}}"}""");

        // Act
        var token = await service.ExchangeCodeForTokenAsync("one-time-code", State, TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(token);
        Assert.Contains("bad_verification_code", logger.Output);
        AssertContainsNone(logger.Output, RefreshToken, State, "one-time-code");
    }

    [Fact]
    public async Task ExchangeCodeForTokenAsync_WithUnknownState_DoesNotLogTheState()
    {
        // Arrange
        var logger = new RecordingLogger<GitHubAuthService>();
        var service = CreateAuthService(logger, "{}");

        // Act
        var token = await service.ExchangeCodeForTokenAsync("one-time-code", "unknown-state", TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(token);
        AssertContainsNone(logger.Output, "unknown-state", "one-time-code");
    }

    [Fact]
    public async Task TelegramWebhook_WithTextMessage_DoesNotLogTheBody()
    {
        // Arrange
        var logger = new RecordingLogger<TelegramBotFunction>();
        var function = new TelegramBotFunction(Mock.Of<ITelegramService>(), logger, Mock.Of<IHostApplicationLifetime>(), TestOptions.Telegram);
        var request = new FakeHttpRequestData(
            "POST",
            "https://bot.example/api/webhook/telegram",
            $$$"""{"update_id":7,"message":{"message_id":1,"date":1766650000,"chat":{"id":5,"type":"private"},"text":"{{{PrivateText}}}"}}""");

        request.Headers.Add("X-Telegram-Bot-Api-Secret-Token", TestOptions.Telegram.Value.WebhookSecret);

        // Act
        var response = await function.Run(request);

        // Assert
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        AssertContainsNone(logger.Output, "my private words");
    }

    [Fact]
    public async Task HandleUpdateAsync_WithTextMessage_DoesNotLogTheText()
    {
        // Arrange
        var serviceLogger = new RecordingLogger<TelegramService>();
        var handlerLogger = new RecordingLogger<CommandHandler>();
        var commandLogger = new RecordingLogger<UnhandledCommand>();
        var bot = new Mock<ITelegramBotClient>();
        bot.Setup(b => b.SendRequest(It.IsAny<IRequest<Message>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Message());
        var handler = new CommandHandler([new UnhandledCommand(bot.Object, commandLogger)], new BotIdentity(bot.Object), handlerLogger);
        var service = new TelegramService(bot.Object, serviceLogger, handler);

        // Act
        await service.HandleUpdateAsync(CreateMessage(), TestContext.Current.CancellationToken);

        // Assert
        Assert.NotEmpty(handlerLogger.Output);
        AssertContainsNone(serviceLogger.Output + handlerLogger.Output + commandLogger.Output, "my private words");
    }

    [Fact]
    public async Task HandleUpdateAsync_WhenCommandFails_DoesNotLogTheText()
    {
        // Arrange
        var serviceLogger = new RecordingLogger<TelegramService>();
        var handlerLogger = new RecordingLogger<CommandHandler>();
        var command = new Mock<ICommand>();
        command.Setup(c => c.CanExecute(It.IsAny<Message>())).Returns(true);
        command.Setup(c => c.Execute(It.IsAny<Message>(), It.IsAny<CancellationToken>())).ThrowsAsync(new InvalidOperationException("boom"));
        var handler = new CommandHandler([command.Object], new BotIdentity(Mock.Of<ITelegramBotClient>()), handlerLogger);
        var service = new TelegramService(Mock.Of<ITelegramBotClient>(), serviceLogger, handler);

        // Act
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.HandleUpdateAsync(CreateMessage(), TestContext.Current.CancellationToken));

        // Assert
        Assert.Contains("boom", handlerLogger.Output + serviceLogger.Output);
        AssertContainsNone(serviceLogger.Output + handlerLogger.Output, "my private words");
    }

    [Fact]
    public async Task SetupWebhook_WhenTelegramFails_DoesNotReturnExceptionDetails()
    {
        // Arrange
        var logger = new RecordingLogger<SetupWebhookFunction>();
        var bot = new Mock<ITelegramBotClient>();
        bot.Setup(b => b.SendRequest(It.IsAny<IRequest<bool>>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("internal details"));
        var function = new SetupWebhookFunction(logger, bot.Object, TestOptions.Bot, TestOptions.Telegram);

        // Act
        var response = await function.Run(new FakeHttpRequestData("POST", "https://bot.example/api/setup/webhook"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.DoesNotContain("internal details", ((FakeHttpResponseData)response).ReadBody());
        Assert.Contains("internal details", logger.Output);
    }

    private static GitHubAuthService CreateAuthService(RecordingLogger<GitHubAuthService> logger, string tokenResponse)
    {
        var db = new Mock<IDbService>();
        db.Setup(d => d.TakeAuthStateAsync(State, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GitHubAuthState { UserId = 5, State = State, ExpiresAt = DateTime.UtcNow.AddMinutes(5) });
        var httpClient = new HttpClient(new StubHttpMessageHandler(request =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(request.RequestUri!.Host == "github.com" ? tokenResponse : "{}")
            }));

        return new GitHubAuthService(db.Object, TestOptions.GitHub, TestOptions.Bot, TimeProvider.System, httpClient, logger);
    }

    private static Message CreateMessage() =>
        new() { Text = PrivateText, Chat = new Chat { Id = 5, Type = ChatType.Private }, From = new User { Id = 5 } };

    private static void AssertContainsNone(string output, params string[] secrets) =>
        Assert.All(secrets, secret => Assert.DoesNotContain(secret, output));
}
