using Moq;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using TelegramBotForGitHub.Commands.GitHubCommands;
using TelegramBotForGitHub.Models;
using TelegramBotForGitHub.Services.Interfaces;
using TelegramBotForGitHub.Tests.TestSupport;

namespace TelegramBotForGitHub.Tests;

public sealed class StatusCommandTests
{
    private readonly TelegramBotRecorder _bot = new();
    private readonly Mock<IGitHubAuthService> _auth = new();
    private readonly Mock<IDbService> _db = new();

    [Fact]
    public async Task Execute_WhenAuthorized_ShowsConnectionAndActiveSubscriptions()
    {
        // Arrange
        _auth.Setup(a => a.IsUserAuthorizedAsync(5, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        _db.Setup(d => d.GetChatSubscriptionsAsync(-100, It.IsAny<CancellationToken>())).ReturnsAsync(
        [
            new ChatSubscription { IsActive = true },
            new ChatSubscription { IsActive = true },
            new ChatSubscription { IsActive = false }
        ]);

        // Act
        await CreateCommand().Execute(CreateMessage(), TestContext.Current.CancellationToken);

        // Assert
        var reply = Assert.Single(_bot.Sent);
        Assert.Equal(ParseMode.Html, reply.ParseMode);
        Assert.Contains("GitHub: connected", reply.Text);
        Assert.Contains("Active subscriptions in this chat: 2", reply.Text);
    }

    [Fact]
    public async Task Execute_WhenNotAuthorized_PointsToAuth()
    {
        // Arrange
        _db.Setup(d => d.GetChatSubscriptionsAsync(-100, It.IsAny<CancellationToken>())).ReturnsAsync([]);

        // Act
        await CreateCommand().Execute(CreateMessage(), TestContext.Current.CancellationToken);

        // Assert
        var reply = Assert.Single(_bot.Sent);
        Assert.Contains("GitHub: not connected", reply.Text);
        Assert.Contains("/auth", reply.Text);
        Assert.Contains("Active subscriptions in this chat: 0", reply.Text);
    }

    private StatusCommand CreateCommand() => new(_bot.Client, _auth.Object, _db.Object);

    private static Message CreateMessage() =>
        new()
        {
            Text = "/status",
            Chat = new Chat { Id = -100, Type = ChatType.Supergroup },
            From = new User { Id = 5, FirstName = "Bohdan" }
        };
}
