using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using TelegramBotForGitHub.Commands.Core;
using TelegramBotForGitHub.Services.Interfaces;

namespace TelegramBotForGitHub.Commands.GitHubCommands;

public sealed class StatusCommand(
    ITelegramBotClient telegramClient,
    IGitHubAuthService authService,
    IDbService dbService) : TextBasedCommand
{
    protected override string Pattern => "status";

    public override async Task Execute(Message message)
    {
        var isAuthorized = message.From is { } user && await authService.IsUserAuthorizedAsync(user.Id);
        var subscriptions = await dbService.GetChatSubscriptionsAsync(message.Chat.Id);
        var connection = isAuthorized
            ? "✅ GitHub: connected"
            : "🔐 GitHub: not connected. Use /auth to connect your account";

        await telegramClient.SendMessage(
            chatId: message.Chat.Id,
            text: $"""
                📊 <b>Bot status</b>

                🤖 Bot: running
                {connection}
                🔔 Active subscriptions in this chat: {subscriptions.Count(subscription => subscription.IsActive)}

                Use /subrepos to see the subscriptions.
                """,
            parseMode: ParseMode.Html);
    }
}
