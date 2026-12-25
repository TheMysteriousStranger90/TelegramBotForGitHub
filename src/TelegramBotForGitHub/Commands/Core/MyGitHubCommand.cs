using Telegram.Bot;
using Telegram.Bot.Types;
using TelegramBotForGitHub.Services.Interfaces;

namespace TelegramBotForGitHub.Commands.Core;

/// <summary>A list from the caller's own GitHub account.</summary>
public abstract class MyGitHubCommand(ITelegramBotClient telegramClient, IGitHubAuthService authService)
    : GitHubListCommand(telegramClient)
{
    public const string NotConnectedText = "🔐 Connect your GitHub account first: send /auth.";

    public override async Task Execute(Message message, CancellationToken cancellationToken)
    {
        var token = message.From is { } user
            ? await authService.GetUserTokenAsync(user.Id, cancellationToken)
            : null;
        var listing = token is null
            ? GitHubListing.Text(NotConnectedText)
            : await LoadAsync(token.AccessToken, cancellationToken);

        await SendAsync(message.Chat.Id, listing, cancellationToken);
    }

    protected abstract Task<GitHubListing> LoadAsync(string accessToken, CancellationToken cancellationToken);
}
