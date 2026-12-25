using Telegram.Bot;
using TelegramBotForGitHub.Commands.Core;
using TelegramBotForGitHub.Services;
using TelegramBotForGitHub.Services.Interfaces;

namespace TelegramBotForGitHub.Commands.GitHubCommands;

public sealed class MyReposCommand(
    ITelegramBotClient telegramClient,
    IGitHubAuthService authService,
    GitHubApiClient gitHub) : MyGitHubCommand(telegramClient, authService)
{
    protected override string Pattern => "myrepos";

    protected override async Task<GitHubListing> LoadAsync(string accessToken, CancellationToken cancellationToken)
    {
        var result = await gitHub.GetMyRepositoriesAsync(accessToken, cancellationToken);
        return result.Value is { } page
            ? GitHubListing.Create(
                page,
                "📂 Your repositories",
                "📂 No repositories found.",
                "https://github.com/settings/repositories",
                GitHubListing.FormatRepository)
            : GitHubListing.Error(result.Error);
    }
}
