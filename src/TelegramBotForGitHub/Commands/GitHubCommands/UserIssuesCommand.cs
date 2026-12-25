using Telegram.Bot;
using TelegramBotForGitHub.Commands.Core;
using TelegramBotForGitHub.Services;
using TelegramBotForGitHub.Services.Interfaces;

namespace TelegramBotForGitHub.Commands.GitHubCommands;

public sealed class UserIssuesCommand(
    ITelegramBotClient telegramClient,
    IGitHubAuthService authService,
    GitHubApiClient gitHub) : UserGitHubCommand(telegramClient, authService)
{
    protected override string Pattern => "userissues";

    protected override async Task<GitHubListing> LoadAsync(
        string username, string? accessToken, CancellationToken cancellationToken)
    {
        var query = $"is:issue is:open is:public author:{username}";
        var result = await gitHub.SearchIssuesAsync(query, accessToken, cancellationToken);
        return result.Value is { } page
            ? GitHubListing.Create(
                page,
                $"🐛 Open issues by {username}",
                $"📂 User {TelegramHtml.Code(username)} has no open public issues.",
                GitHubListing.SearchUrl(query, pullRequests: false),
                GitHubListing.FormatIssue)
            : Error(result.Error, username);
    }
}
