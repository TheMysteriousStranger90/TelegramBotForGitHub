using Telegram.Bot;
using TelegramBotForGitHub.Commands.Core;
using TelegramBotForGitHub.Services;
using TelegramBotForGitHub.Services.Interfaces;

namespace TelegramBotForGitHub.Commands.GitHubCommands;

public sealed class MyIssuesCommand(
    ITelegramBotClient telegramClient,
    IGitHubAuthService authService,
    GitHubApiClient gitHub) : MyGitHubCommand(telegramClient, authService)
{
    protected override string Pattern => "myissues";

    protected override async Task<GitHubListing> LoadAsync(string accessToken, CancellationToken cancellationToken)
    {
        var result = await gitHub.SearchIssuesAsync("is:issue is:open assignee:@me", accessToken, cancellationToken);
        return result.Value is { } page
            ? GitHubListing.Create(
                page,
                "🐛 Open issues assigned to you",
                "🎉 No open issues assigned to you. Great job!",
                "https://github.com/issues/assigned",
                GitHubListing.FormatIssue)
            : GitHubListing.Error(result.Error);
    }
}
