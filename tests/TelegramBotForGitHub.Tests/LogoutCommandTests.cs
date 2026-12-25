using Moq;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using TelegramBotForGitHub.Commands.GitHubCommands;
using TelegramBotForGitHub.Services;
using TelegramBotForGitHub.Services.Interfaces;
using TelegramBotForGitHub.Tests.TestSupport;

namespace TelegramBotForGitHub.Tests;

public sealed class LogoutCommandTests
{
    [Theory]
    [InlineData(LogoutResult.NotConnected, "not currently logged in")]
    [InlineData(LogoutResult.Revoked, "has been revoked")]
    [InlineData(LogoutResult.NotConfirmed, "https://github.com/settings/apps/authorizations")]
    public async Task Execute_TellsWhatReallyHappened(LogoutResult result, string expected)
    {
        // Arrange
        var bot = new TelegramBotRecorder();
        var auth = new Mock<IGitHubAuthService>();
        auth.Setup(a => a.LogoutUserAsync(5, It.IsAny<CancellationToken>())).ReturnsAsync(result);

        // Act
        await new LogoutCommand(bot.Client, auth.Object).Execute(
            new Message
            {
                Text = "/logout",
                Chat = new Chat { Id = 5, Type = ChatType.Private },
                From = new User { Id = 5, FirstName = "Bohdan" }
            },
            TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains(expected, Assert.Single(bot.Sent).Text);
    }
}
