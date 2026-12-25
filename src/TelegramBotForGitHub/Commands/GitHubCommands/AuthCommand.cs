using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using TelegramBotForGitHub.Commands.Core;
using TelegramBotForGitHub.Services;
using TelegramBotForGitHub.Services.Interfaces;

namespace TelegramBotForGitHub.Commands.GitHubCommands
{
    public class AuthCommand : TextBasedCommand
    {
        protected override string Pattern => "auth";

        private readonly ITelegramBotClient _bot;
        private readonly IGitHubAuthService _auth;
        private readonly BotIdentity _botIdentity;
        private readonly ILogger<AuthCommand> _logger;

        public AuthCommand(
            ITelegramBotClient botClient,
            IGitHubAuthService gitHubAuthService,
            BotIdentity botIdentity,
            ILogger<AuthCommand> logger)
        {
            _bot    = botClient;
            _auth   = gitHubAuthService;
            _botIdentity = botIdentity;
            _logger = logger;
        }

        public override async Task Execute(Message message, CancellationToken cancellationToken)
        {
            var chatId = message.Chat.Id;
            var userId = message.From?.Id ?? 0;
            if (userId == 0)
            {
                await _bot.SendMessage(chatId, "❌ Cannot identify you.", cancellationToken: cancellationToken);
                return;
            }

            // Whoever opens the link connects their GitHub account to this user, so a group must never see it.
            if (message.Chat.Type != ChatType.Private)
            {
                var username = await _botIdentity.GetUsernameAsync(cancellationToken);
                await _bot.SendMessage(
                    chatId,
                    $"🔐 For your security, /auth works only in a private chat. Open https://t.me/{username} and send /auth there.",
                    cancellationToken: cancellationToken);
                return;
            }

            var processing = await _bot.SendMessage(
                chatId, "🔄 Checking your authorization...", cancellationToken: cancellationToken);

            bool isAuth;
            try
            {
                isAuth = await _auth.IsUserAuthorizedAsync(userId, cancellationToken)
                    .WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
            }
            catch
            {
                isAuth = false;
            }

            if (isAuth)
            {
                _logger.LogInformation("User {UserId} already authorized", userId);
                await _bot.EditMessageText(
                    chatId, processing.MessageId,
                    "✅ You’re already authenticated!\nUse /profile, /myrepos, /subscribe, /status.",
                    cancellationToken: cancellationToken);
                return;
            }

            string url;
            try
            {
                url = await _auth.GetAuthorizationUrl(userId, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to build auth URL for {UserId}", userId);
                await _bot.EditMessageText(
                    chatId, processing.MessageId,
                    "❌ Cannot generate auth link, try later.", cancellationToken: cancellationToken);
                return;
            }

            var text = $"""
                🔐 <b>GitHub Authorization Required</b>

                {TelegramHtml.Link("Authorize Here", url)}

                <i>The link works once and expires in 10 minutes.</i>
                """;

            await _bot.EditMessageText(
                chatId, processing.MessageId,
                text,
                parseMode: ParseMode.Html,
                linkPreviewOptions: new LinkPreviewOptions { IsDisabled = true },
                cancellationToken: cancellationToken);

            _logger.LogInformation("Sent auth link to user {UserId}", userId);
        }
    }
}
