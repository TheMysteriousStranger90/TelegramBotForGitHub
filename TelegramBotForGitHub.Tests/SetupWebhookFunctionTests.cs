using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Telegram.Bot;
using Telegram.Bot.Requests;
using Telegram.Bot.Requests.Abstractions;
using TelegramBotForGitHub.Functions;
using TelegramBotForGitHub.Tests.TestSupport;

namespace TelegramBotForGitHub.Tests;

public sealed class SetupWebhookFunctionTests
{
    [Fact]
    public async Task Run_RegistersTheAddressWithTheSecretAndDoesNotReturnIt()
    {
        // Arrange
        SetWebhookRequest? sent = null;
        var bot = new Mock<ITelegramBotClient>();
        bot.Setup(b => b.SendRequest(It.IsAny<IRequest<bool>>(), It.IsAny<CancellationToken>()))
            .Callback((IRequest<bool> request, CancellationToken _) => sent = request as SetWebhookRequest)
            .ReturnsAsync(true);
        var function = new SetupWebhookFunction(
            NullLogger<SetupWebhookFunction>.Instance, bot.Object, TestOptions.Bot, TestOptions.Telegram);

        // Act
        var response = await function.Run(
            new FakeHttpRequestData("POST", "https://bot.example/api/setup/webhook"),
            TestContext.Current.CancellationToken);

        // Assert
        var secret = TestOptions.Telegram.Value.WebhookSecret;
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("https://bot.example/api/webhook/telegram", sent?.Url);
        Assert.Equal(secret, sent?.SecretToken);
        Assert.DoesNotContain(secret, ((FakeHttpResponseData)response).ReadBody());
    }
}
