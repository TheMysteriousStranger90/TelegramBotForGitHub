using Telegram.Bot;
using TelegramBotForGitHub.Commands.Core;
using TelegramBotForGitHub.Models;
using TelegramBotForGitHub.Services;
using TelegramBotForGitHub.Services.Interfaces;

namespace TelegramBotForGitHub.Commands.GitHubCommands;

public sealed class MyNotificationsCommand(
    ITelegramBotClient telegramClient,
    IGitHubAuthService authService,
    GitHubApiClient gitHub) : MyGitHubCommand(telegramClient, authService)
{
    private const string InboxUrl = "https://github.com/notifications";

    protected override string Pattern => "mynotifications";

    protected override async Task<GitHubListing> LoadAsync(string accessToken, CancellationToken cancellationToken)
    {
        var result = await gitHub.GetNotificationsAsync(accessToken, cancellationToken);
        if (result.Error is GitHubError.Forbidden or GitHubError.NotFound)
        {
            return GitHubListing.Text(
                "ℹ️ GitHub does not let GitHub Apps read notifications, so the bot cannot show them.\n" +
                TelegramHtml.Link("Open your inbox on GitHub", InboxUrl));
        }

        return result.Value is { } page
            ? GitHubListing.Create(
                page,
                "🔔 Your unread notifications",
                "🎉 No unread notifications! You're all caught up.",
                InboxUrl,
                Format)
            : GitHubListing.Error(result.Error);
    }

    private static string Format(GitHubNotification notification) =>
        $"• {TelegramHtml.Link(TelegramHtml.Truncate(notification.Subject.Title, 200), notification.WebUrl)}\n" +
        $"{TelegramHtml.Escape(notification.Repository.FullName)} · {TelegramHtml.Escape(notification.Subject.Type)} · " +
        $"{TelegramHtml.Escape(notification.Reason)} · {notification.UpdatedAt:yyyy-MM-dd}";
}
