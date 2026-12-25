using System.Net;
using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using TelegramBotForGitHub.Commands.Core;

namespace TelegramBotForGitHub.Commands.GitHubCommands
{
    /// <summary>
    /// Answers commands that nothing else matched. Must be registered last.
    /// In a group it stays silent unless the command names this bot.
    /// </summary>
    public class UnhandledCommand : ICommand
    {
        private const int MaxShownLength = 64;

        private readonly ITelegramBotClient _telegramClient;
        private readonly ILogger<UnhandledCommand> _logger;

        public UnhandledCommand(ITelegramBotClient telegramClient, ILogger<UnhandledCommand> logger)
        {
            _telegramClient = telegramClient;
            _logger = logger;
        }

        public bool CanExecute(Message message) =>
            CommandText.Parse(message.Text) is { } command &&
            (message.Chat.Type == ChatType.Private || command.Mention is not null);

        public async Task Execute(Message message, CancellationToken cancellationToken)
        {
            _logger.LogInformation("UnhandledCommand: Replying to user {UserId}", message.From?.Id);

            var name = CommandText.Parse(message.Text)?.Name ?? string.Empty;
            var shownName = name.Length > MaxShownLength ? name[..MaxShownLength] + "…" : name;

            await _telegramClient.SendMessage(
                chatId: message.Chat.Id,
                text: $"""
                    ❓ <b>Unknown command</b>

                    I don't recognize the command <code>/{WebUtility.HtmlEncode(shownName)}</code>.

                    <b>Available commands:</b>
                    • /help - Show all available commands
                    • /start - Show welcome message
                    • /status - Show connection status
                    • /auth - Authorize with GitHub
                    • /profile - Show GitHub profile
                    • /myrepos - List your repositories
                    • /subscribe - Subscribe to repository notifications

                    Use /help for a complete list of commands.
                    """,
                parseMode: ParseMode.Html,
                cancellationToken: cancellationToken);
        }
    }
}
