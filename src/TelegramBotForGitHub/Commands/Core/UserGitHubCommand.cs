using System.Text.RegularExpressions;
using Telegram.Bot;
using Telegram.Bot.Types;
using TelegramBotForGitHub.Models;
using TelegramBotForGitHub.Services.Interfaces;

namespace TelegramBotForGitHub.Commands.Core;

/// <summary>A list of public data of the GitHub user named in the message.</summary>
public abstract partial class UserGitHubCommand(ITelegramBotClient telegramClient, IGitHubAuthService authService)
    : GitHubListCommand(telegramClient)
{
    public override async Task Execute(Message message, CancellationToken cancellationToken)
    {
        // The name becomes a part of the request, so nothing but a valid name may pass.
        if (message.Text?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) is not [_, var argument] ||
            Username().Match(argument) is not { Success: true } match)
        {
            var usage = $"Usage: {TelegramHtml.Code($"/{Pattern} <github-username>")}\n" +
                        $"Example: {TelegramHtml.Code($"/{Pattern} octocat")}";
            await SendAsync(message.Chat.Id, GitHubListing.Text(usage), cancellationToken);
            return;
        }

        // Works without an account too, but GitHub allows far fewer anonymous requests.
        var token = message.From is { } user
            ? await authService.GetUserTokenAsync(user.Id, cancellationToken)
            : null;

        var listing = await LoadAsync(match.Groups["name"].Value, token?.AccessToken, cancellationToken);
        await SendAsync(message.Chat.Id, listing, cancellationToken);
    }

    protected abstract Task<GitHubListing> LoadAsync(
        string username, string? accessToken, CancellationToken cancellationToken);

    protected static GitHubListing Error(GitHubError? error, string username) =>
        error is GitHubError.NotFound or GitHubError.Invalid
            ? GitHubListing.Text($"❌ User {TelegramHtml.Code(username)} not found, or the profile is hidden.")
            : GitHubListing.Error(error);

    [GeneratedRegex("^@?(?<name>[A-Za-z0-9][A-Za-z0-9_-]{0,38})$")]
    private static partial Regex Username();
}
