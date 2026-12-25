using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using TelegramBotForGitHub.Commands.Core;
using TelegramBotForGitHub.Services.Interfaces;

namespace TelegramBotForGitHub.Commands.GitHubCommands;

public sealed class UnsubscribeCommand(ITelegramBotClient telegramClient, IDbService dbService) : TextBasedCommand
{
    private const string Usage = """
        ❌ Please name a repository.

        <b>Usage:</b> <code>/unsubscribe owner/repo</code>
        <b>Example:</b> <code>/unsubscribe microsoft/dotnet</code>
        """;

    protected override string Pattern => "unsubscribe";

    public override async Task Execute(Message message, CancellationToken cancellationToken)
    {
        await telegramClient.SendMessage(
            message.Chat.Id,
            await UnsubscribeAsync(message, cancellationToken),
            parseMode: ParseMode.Html,
            cancellationToken: cancellationToken);
    }

    private async Task<string> UnsubscribeAsync(Message message, CancellationToken cancellationToken)
    {
        if (message.Text?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) is not [_, var argument, ..] ||
            RepositoryName.Parse(argument) is not { } requestedName)
        {
            return Usage;
        }

        var active = (await dbService.GetChatSubscriptionsAsync(message.Chat.Id, cancellationToken))
            .Where(subscription =>
                subscription.IsActive &&
                subscription.RepositoryName.Equals(requestedName, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (active.Count == 0)
        {
            return $"ℹ️ This chat is not subscribed to {TelegramHtml.Code(requestedName)}.\n" +
                   "Use /subrepos to see the active subscriptions.";
        }

        foreach (var subscription in active)
        {
            subscription.IsActive = false;
            await dbService.UpdateSubscriptionAsync(subscription, cancellationToken);
        }

        var name = active[0].RepositoryName;
        return $"""
            ✅ <b>Unsubscribed from</b> {TelegramHtml.Escape(name)}

            You will no longer receive notifications for this repository.
            To subscribe again: {TelegramHtml.Code($"/subscribe {name}")}
            """;
    }
}
