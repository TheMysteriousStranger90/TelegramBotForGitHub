using Microsoft.Extensions.Options;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using TelegramBotForGitHub.Commands.Core;
using TelegramBotForGitHub.Models;
using TelegramBotForGitHub.Models.Configuration;
using TelegramBotForGitHub.Services;
using TelegramBotForGitHub.Services.Interfaces;

namespace TelegramBotForGitHub.Commands.GitHubCommands;

public sealed class SubscribeCommand(
    ITelegramBotClient telegramClient,
    IDbService dbService,
    IGitHubAuthService authService,
    GitHubApiClient gitHub,
    IOptions<BotConfiguration> botOptions) : TextBasedCommand
{
    private static readonly string EventNames = string.Join(", ", GitHubEvents.Supported);

    private static readonly string Usage = $"""
        ❌ Please name a repository.

        <b>Usage:</b> <code>/subscribe owner/repo [events]</code>

        <b>Examples:</b>
        • <code>/subscribe microsoft/dotnet</code>
        • <code>/subscribe microsoft/dotnet push,pull_request</code>
        • <code>/subscribe microsoft/dotnet all</code>

        <b>Available events:</b> {EventNames}
        Without events you get {string.Join(", ", GitHubEvents.Default)}.
        """;

    protected override string Pattern => "subscribe";

    public override async Task Execute(Message message, CancellationToken cancellationToken)
    {
        await telegramClient.SendMessage(
            message.Chat.Id,
            await SubscribeAsync(message, cancellationToken),
            parseMode: ParseMode.Html,
            linkPreviewOptions: new LinkPreviewOptions { IsDisabled = true },
            cancellationToken: cancellationToken);
    }

    private async Task<string> SubscribeAsync(Message message, CancellationToken cancellationToken)
    {
        var arguments = message.Text?.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) ?? [];
        if (arguments.Length < 2 || RepositoryName.Parse(arguments[1]) is not { } requestedName)
        {
            return Usage;
        }

        var requestedEvents = string.Join(',', arguments[2..])
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(name => name.ToLowerInvariant())
            .ToHashSet();
        var unknownEvents = requestedEvents.Except([.. GitHubEvents.Supported, GitHubEvents.All]).ToList();
        if (unknownEvents.Count > 0)
        {
            var names = TelegramHtml.Truncate(string.Join(", ", unknownEvents), 200);
            return $"❌ Unknown events: {TelegramHtml.Escape(names)}\n<b>Available events:</b> {EventNames}";
        }

        List<string> events = requestedEvents switch
        {
            { Count: 0 } => [.. GitHubEvents.Default],
            _ when requestedEvents.Contains(GitHubEvents.All) => [.. GitHubEvents.Supported],
            _ => [.. GitHubEvents.Supported.Where(requestedEvents.Contains)]
        };

        var token = message.From is { } user
            ? await authService.GetUserTokenAsync(user.Id, cancellationToken)
            : null;
        if (token is null)
        {
            return MyGitHubCommand.NotConnectedText;
        }

        // Only someone who can see the repository may receive its events.
        var result = await gitHub.GetRepositoryAsync(requestedName, token.AccessToken, cancellationToken);
        if (result.Value is not { } repository)
        {
            return result.Error is GitHubError.NotFound or GitHubError.Forbidden
                ? $"❌ Repository {TelegramHtml.Code(requestedName)} does not exist, or you have no access to it.\n\n" +
                  "If it is private, install the bot's GitHub App in it first."
                : GitHubListing.Describe(result.Error);
        }

        var saved = await SaveAsync(message, repository, events, cancellationToken);

        return saved switch
        {
            SaveResult.Unchanged =>
                $"ℹ️ You are already subscribed to {TelegramHtml.Bold(repository.FullName)}: {string.Join(", ", events)}.",
            SaveResult.Updated => Describe("Updated subscription for", message, repository, events),
            _ => Describe("Subscribed to", message, repository, events)
        };
    }

    private async Task<SaveResult> SaveAsync(
        Message message,
        GitHubRepositorySummary repository,
        List<string> events,
        CancellationToken cancellationToken)
    {
        // GitHub names ignore case, but webhooks carry the official one. Older rows may hold what the user typed.
        var stored = (await dbService.GetChatSubscriptionsAsync(message.Chat.Id, cancellationToken))
            .Where(subscription => subscription.RepositoryUrl.Equals(repository.HtmlUrl, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(subscription => subscription.RepositoryUrl == repository.HtmlUrl)
            .ToList();
        if (stored.Count == 0)
        {
            await dbService.CreateSubscriptionAsync(
                new ChatSubscription
                {
                    ChatId = message.Chat.Id,
                    UserId = message.From?.Id,
                    RepositoryUrl = repository.HtmlUrl,
                    Events = events
                },
                cancellationToken);
            return SaveResult.Created;
        }

        var current = stored[0];
        var hasOfficialName = current.RepositoryUrl == repository.HtmlUrl;
        var wasActive = current.IsActive;
        if (stored.Count == 1 && hasOfficialName && wasActive && current.Events.ToHashSet().SetEquals(events))
        {
            return SaveResult.Unchanged;
        }

        var outdatedUrls = stored.Select(row => row.RepositoryUrl).Where(url => url != repository.HtmlUrl).ToList();
        current.RepositoryUrl = repository.HtmlUrl;
        current.Events = events;
        current.IsActive = true;
        await dbService.UpdateSubscriptionAsync(current, cancellationToken);
        foreach (var url in outdatedUrls)
        {
            await dbService.DeleteSubscriptionAsync(message.Chat.Id, url, cancellationToken);
        }

        return wasActive ? SaveResult.Updated : SaveResult.Created;
    }

    private string Describe(string action, Message message, GitHubRepositorySummary repository, List<string> events)
    {
        var privacyNote = repository.Private && message.Chat.Type != ChatType.Private
            ? "\n\n🔒 The repository is private. Everyone in this chat will see its events."
            : string.Empty;

        return $"""
            ✅ <b>{action}</b> {TelegramHtml.Link(repository.FullName, repository.HtmlUrl)}

            <b>Events:</b> {string.Join(", ", events)}{privacyNote}

            💡 Events come from the repositories where the bot's GitHub App is installed, or that have a webhook to {TelegramHtml.Code($"{botOptions.Value.BaseUrl}/api/webhook/github")}.
            """;
    }

    private enum SaveResult
    {
        Created,
        Updated,
        Unchanged
    }
}
