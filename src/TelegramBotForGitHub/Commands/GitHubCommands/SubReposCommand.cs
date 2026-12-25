using Telegram.Bot;
using Telegram.Bot.Types;
using TelegramBotForGitHub.Commands.Core;
using TelegramBotForGitHub.Models;
using TelegramBotForGitHub.Services.Interfaces;

namespace TelegramBotForGitHub.Commands.GitHubCommands;

public sealed class SubReposCommand(
    ITelegramBotClient telegramClient,
    IGitHubAuthService authService,
    IDbService dbService) : GitHubListCommand(telegramClient)
{
    protected override string Pattern => "subrepos";

    public override async Task Execute(Message message, CancellationToken cancellationToken)
    {
        var listing = message.From is { } user && await authService.IsUserAuthorizedAsync(user.Id, cancellationToken)
            ? CreateListing(await dbService.GetChatSubscriptionsAsync(message.Chat.Id, cancellationToken))
            : GitHubListing.Text(MyGitHubCommand.NotConnectedText);

        await SendAsync(message.Chat.Id, listing, cancellationToken);
    }

    private static GitHubListing CreateListing(List<ChatSubscription> subscriptions)
    {
        var active = subscriptions
            .Where(subscription => subscription.IsActive)
            .OrderBy(subscription => subscription.RepositoryUrl, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (active.Count == 0)
        {
            return GitHubListing.Text(
                """
                📭 <b>No active subscriptions</b>

                • <code>/subscribe owner/repo</code> - subscribe to a repository
                • /myrepos - see your GitHub repositories
                """);
        }

        return new GitHubListing(
            $"📋 <b>Repository subscriptions</b>: {active.Count}",
            [.. active.Select(Format)],
            "💡 <code>/subscribe owner/repo events</code> changes the events, " +
            "<code>/unsubscribe owner/repo</code> stops them.");
    }

    private static string Format(ChatSubscription subscription) =>
        $"• {TelegramHtml.Link(subscription.RepositoryName, subscription.RepositoryUrl)}\n" +
        $"{TelegramHtml.Escape(string.Join(", ", subscription.Events.Select(GitHubEvents.Describe)))} · " +
        $"since {subscription.CreatedAt:yyyy-MM-dd}";
}
