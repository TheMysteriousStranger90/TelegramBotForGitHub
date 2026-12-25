using Telegram.Bot;
using TelegramBotForGitHub.Commands.Core;
using TelegramBotForGitHub.Services;
using TelegramBotForGitHub.Services.Interfaces;

namespace TelegramBotForGitHub.Commands.GitHubCommands;

public sealed class MyPullRequestsCommand(
    ITelegramBotClient telegramClient,
    IGitHubAuthService authService,
    GitHubApiClient gitHub) : MyGitHubCommand(telegramClient, authService)
{
    protected override string Pattern => "mypullrequests";

    protected override async Task<GitHubListing> LoadAsync(string accessToken, CancellationToken cancellationToken)
    {
        const string query = "is:pull-request is:open involves:@me";
        var result = await gitHub.SearchIssuesAsync(query, accessToken, cancellationToken);
        return result.Value is { } page
            ? GitHubListing.Create(
                page,
                "🔀 Open pull requests involving you",
                "🎉 No open pull requests involving you. Looks clean!",
                GitHubListing.SearchUrl(query, pullRequests: true),
                GitHubListing.FormatIssue)
            : GitHubListing.Error(result.Error);
    }
}
