using Telegram.Bot;
using TelegramBotForGitHub.Commands.Core;
using TelegramBotForGitHub.Models;
using TelegramBotForGitHub.Services;
using TelegramBotForGitHub.Services.Interfaces;

namespace TelegramBotForGitHub.Commands.GitHubCommands;

public sealed class UserNotificationsCommand(
    ITelegramBotClient telegramClient,
    IGitHubAuthService authService,
    GitHubApiClient gitHub) : UserGitHubCommand(telegramClient, authService)
{
    protected override string Pattern => "usernotifications";

    protected override async Task<GitHubListing> LoadAsync(
        string username, string? accessToken, CancellationToken cancellationToken)
    {
        // Two searches: GitHub does not return issues and pull requests together for a GitHub App token.
        var issuesQuery = $"is:issue is:open is:public mentions:{username}";
        var results = await Task.WhenAll(
            gitHub.SearchIssuesAsync(issuesQuery, accessToken, cancellationToken),
            gitHub.SearchIssuesAsync(
                $"is:pull-request is:open is:public mentions:{username}", accessToken, cancellationToken));
        if (results is not [{ Value: { } issues }, { Value: { } pullRequests }])
        {
            return Error(results.First(result => result.Value is null).Error, username);
        }

        var latest = issues.Items
            .Concat(pullRequests.Items)
            .OrderByDescending(item => item.UpdatedAt)
            .Take(GitHubApiClient.MaxItems)
            .ToList();
        var total = issues.TotalCount + pullRequests.TotalCount;

        return GitHubListing.Create(
            new GitHubPage<GitHubIssueSummary>(latest, total, total > latest.Count),
            $"🔔 Open mentions of {username}",
            $"📂 User {TelegramHtml.Code(username)} has no open mentions.",
            GitHubListing.SearchUrl(issuesQuery, pullRequests: false),
            GitHubListing.FormatIssue);
    }
}
