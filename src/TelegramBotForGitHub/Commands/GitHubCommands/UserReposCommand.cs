using Telegram.Bot;
using TelegramBotForGitHub.Commands.Core;
using TelegramBotForGitHub.Services;
using TelegramBotForGitHub.Services.Interfaces;

namespace TelegramBotForGitHub.Commands.GitHubCommands;

public sealed class UserReposCommand(
    ITelegramBotClient telegramClient,
    IGitHubAuthService authService,
    GitHubApiClient gitHub) : UserGitHubCommand(telegramClient, authService)
{
    protected override string Pattern => "userrepos";

    protected override async Task<GitHubListing> LoadAsync(
        string username, string? accessToken, CancellationToken cancellationToken)
    {
        var result = await gitHub.GetUserRepositoriesAsync(username, accessToken, cancellationToken);
        return result.Value is { } page
            ? GitHubListing.Create(
                page,
                $"📂 Public repositories of {username}",
                $"📂 User {TelegramHtml.Code(username)} has no public repositories.",
                $"https://github.com/{username}?tab=repositories",
                GitHubListing.FormatRepository)
            : Error(result.Error, username);
    }
}
