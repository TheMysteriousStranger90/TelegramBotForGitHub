using Telegram.Bot;
using Telegram.Bot.Types;
using TelegramBotForGitHub.Commands.Core;
using TelegramBotForGitHub.Models;
using TelegramBotForGitHub.Services.Interfaces;

namespace TelegramBotForGitHub.Commands.GitHubCommands;

public sealed class SubNotificationsCommand(ITelegramBotClient telegramClient, IDbService dbService)
    : GitHubListCommand(telegramClient)
{
    protected override string Pattern => "subnotifications";

    public override async Task Execute(Message message, CancellationToken cancellationToken)
    {
        var logs = await dbService.GetNotificationLogsAsync(message.Chat.Id, cancellationToken);
        var listing = logs.Count == 0
            ? GitHubListing.Text(
                "📭 <b>No recent notifications</b>\n\nThis chat hasn't received any GitHub notifications yet.")
            : new GitHubListing("📰 <b>Recent GitHub notifications</b>", [.. logs.Select(Format)], Footer: null);

        await SendAsync(message.Chat.Id, listing, cancellationToken);
    }

    private static string Format(NotificationLogEntity log)
    {
        var name = log.RepositoryUrl.Replace("https://github.com/", string.Empty);
        return $"• {log.CreatedAt:yyyy-MM-dd HH:mm} UTC · {TelegramHtml.Link(name, log.RepositoryUrl)} · " +
               TelegramHtml.Escape(GitHubEvents.Describe(log.EventType)) +
               (log.Success ? string.Empty : " · ❌ not delivered");
    }
}
