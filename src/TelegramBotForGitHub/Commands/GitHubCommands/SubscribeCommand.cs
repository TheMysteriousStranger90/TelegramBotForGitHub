using Telegram.Bot;
using Telegram.Bot.Types;
using TelegramBotForGitHub.Commands.Core;
using TelegramBotForGitHub.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TelegramBotForGitHub.Models.Configuration;
using TelegramBotForGitHub.Services.Interfaces;

namespace TelegramBotForGitHub.Commands.GitHubCommands;

public class SubscribeCommand : TextBasedCommand
{
    protected override string Pattern => "subscribe";

    private readonly ITelegramBotClient _telegramClient;
    private readonly IDbService _dbService;
    private readonly IGitHubAuthService _authService;
    private readonly BotConfiguration _bot;
    private readonly ILogger<SubscribeCommand> _logger;

    public SubscribeCommand(
        ITelegramBotClient telegramClient,
        IDbService cosmosDbService,
        IGitHubAuthService authService,
        IOptions<BotConfiguration> botOptions,
        ILogger<SubscribeCommand> logger)
    {
        _telegramClient = telegramClient;
        _dbService = cosmosDbService;
        _authService = authService;
        _bot = botOptions.Value;
        _logger = logger;
    }

    public override async Task Execute(Message message, CancellationToken cancellationToken)
    {
        var parts = message.Text?.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        if (parts?.Length < 2)
        {
            await _telegramClient.SendMessage(
                chatId: message.Chat.Id,
                text: "❌ Please specify a repository. \n\n" +
                      "**Usage:** `/subscribe owner/repo [events]`\n\n" +
                      "**Examples:**\n" +
                      "• `/subscribe microsoft/dotnet`\n" +
                      "• `/subscribe microsoft/dotnet push,pull_request`\n\n" +
                      "**Available events:** push, pull_request, issues",
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);
            return;
        }

        var repository = parts?[1];

        if (repository != null && (!repository.Contains('/') || repository.Count(c => c == '/') != 1))
        {
            await _telegramClient.SendMessage(
                chatId: message.Chat.Id,
                text: "❌ Invalid repository format. Use: `owner/repository`\n\n" +
                      "**Example:** `microsoft/dotnet`",
                parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                cancellationToken: cancellationToken);
            return;
        }

        var events = new List<string> { "push", "pull_request", "issues" };
        if (parts != null && parts.Length > 2)
        {
            events = parts[2].Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(e => e.Trim().ToLower())
                .Where(e => new[] { "push", "pull_request", "issues" }.Contains(e))
                .ToList();

            if (!events.Any())
            {
                await _telegramClient.SendMessage(
                    chatId: message.Chat.Id,
                    text: "❌ Invalid events. Available events: `push`, `pull_request`, `issues`",
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
                return;
            }
        }

        try
        {
            var userId = message.From!.Id;
            var chatId = message.Chat.Id;
            var repositoryUrl = $"https://github.com/{repository}";

            var isAuthorized = await _authService.IsUserAuthorizedAsync(userId, cancellationToken);
            if (!isAuthorized)
            {
                await _telegramClient.SendMessage(
                    chatId: chatId,
                    text: "🔐 You need to authorize first. Use `/auth` command to connect your GitHub account.",
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
                return;
            }

            var existingSubscription = await _dbService.GetSubscriptionAsync(chatId, repositoryUrl, cancellationToken);

            if (existingSubscription != null)
            {
                if (existingSubscription.IsActive &&
                    existingSubscription.Events.OrderBy(x => x).SequenceEqual(events.OrderBy(x => x)))
                {
                    await _telegramClient.SendMessage(
                        chatId: chatId,
                        text:
                        $"ℹ️ You are already subscribed to **{repository}** for these events: {string.Join(", ", events)}.",
                        parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                        cancellationToken: cancellationToken);
                    return;
                }

                existingSubscription.Events = events;
                existingSubscription.IsActive = true;
                await _dbService.UpdateSubscriptionAsync(existingSubscription, cancellationToken);

                await _telegramClient.SendMessage(
                    chatId: chatId,
                    text: $"✅ **Updated subscription for {repository}**\n\n" +
                          $"**Events:** {string.Join(", ", events)}\n\n" +
                          $"You'll receive notifications for these events.",
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
            }
            else
            {
                var subscription = new ChatSubscription
                {
                    ChatId = chatId,
                    UserId = userId,
                    RepositoryUrl = repositoryUrl,
                    Events = events
                };

                await _dbService.CreateSubscriptionAsync(subscription, cancellationToken);

                var webhookUrl = $"{_bot.BaseUrl}/api/webhook/github";
                var responseMessage = $"✅ **Subscribed to {repository}**\n\n" +
                                      $"**Events:** {string.Join(", ", events)}\n\n" +
                                      $"You'll receive notifications for these events.\n\n";

                if (!string.IsNullOrEmpty(webhookUrl))
                {
                    responseMessage +=
                        $"💡 **Tip:** Configure GitHub webhook to `{webhookUrl}` to receive real-time notifications.\n\n";
                }

                await _telegramClient.SendMessage(
                    chatId: chatId,
                    text: responseMessage,
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Markdown,
                    cancellationToken: cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error subscribing to repository {Repository} for user {UserId}", repository,
                message.From?.Id);
            await _telegramClient.SendMessage(
                chatId: message.Chat.Id,
                text: $"❌ Failed to subscribe to {repository}\n\n" +
                      $"Please try again later.",
                cancellationToken: cancellationToken);
        }
    }
}
