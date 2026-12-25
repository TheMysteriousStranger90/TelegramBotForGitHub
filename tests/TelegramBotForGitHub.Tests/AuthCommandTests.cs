using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using TelegramBotForGitHub.Commands.GitHubCommands;
using TelegramBotForGitHub.Services;
using TelegramBotForGitHub.Services.Interfaces;
using TelegramBotForGitHub.Tests.TestSupport;

namespace TelegramBotForGitHub.Tests;

public sealed class AuthCommandTests
{
    private const string AuthUrl = "https://github.com/login/oauth/authorize?state=one-time";

    private readonly TelegramBotRecorder _bot = new();
    private readonly Mock<IGitHubAuthService> _auth = new();

    public AuthCommandTests() =>
        _auth.Setup(a => a.GetAuthorizationUrl(5, It.IsAny<CancellationToken>())).ReturnsAsync(AuthUrl);

    [Fact]
    public async Task Execute_InPrivateChat_SendsTheLink()
    {
        // Act
        await ExecuteAsync(ChatType.Private);

        // Assert
        var link = Assert.Single(_bot.Edited, message => message.Text?.Contains(AuthUrl) == true);
        Assert.True(link.LinkPreviewOptions?.IsDisabled);
    }

    [Theory]
    [InlineData(ChatType.Group)]
    [InlineData(ChatType.Supergroup)]
    public async Task Execute_InGroup_CreatesNoLinkAndPointsToThePrivateChat(ChatType chatType)
    {
        // Act
        await ExecuteAsync(chatType);

        // Assert
        var reply = Assert.Single(_bot.Sent);
        Assert.Contains($"https://t.me/{TelegramBotRecorder.Username}", reply.Text);
        Assert.Empty(_bot.Edited);
        Assert.Empty(_auth.Invocations);
    }

    private Task ExecuteAsync(ChatType chatType) =>
        new AuthCommand(_bot.Client, _auth.Object, new BotIdentity(_bot.Client), NullLogger<AuthCommand>.Instance)
            .Execute(
                new Message
                {
                    Text = "/auth",
                    Chat = new Chat { Id = chatType == ChatType.Private ? 5 : -100, Type = chatType },
                    From = new User { Id = 5, FirstName = "Bohdan" }
                },
                TestContext.Current.CancellationToken);
}
