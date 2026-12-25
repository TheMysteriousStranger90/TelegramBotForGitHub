using Microsoft.Extensions.Logging;
using Telegram.Bot.Types;
using TelegramBotForGitHub.Services;

namespace TelegramBotForGitHub.Commands.Core
{
    public class CommandHandler
    {
        private readonly IEnumerable<ICommand> _commands;
        private readonly BotIdentity _botIdentity;
        private readonly ILogger<CommandHandler> _logger;

        public CommandHandler(
            IEnumerable<ICommand> commands,
            BotIdentity botIdentity,
            ILogger<CommandHandler> logger)
        {
            _commands = commands;
            _botIdentity = botIdentity;
            _logger = logger;
        }

        public async Task Execute(Message message, CancellationToken cancellationToken)
        {
            if (message?.Text == null)
            {
                _logger.LogInformation("CommandHandler: Received a message without text. Skipping command execution.");
                return;
            }

            var userId = message.From?.Id;

            _logger.LogInformation("CommandHandler: Processing message from user {UserId}", userId);

            try
            {
                _logger.LogInformation("CommandHandler: Available commands: {Commands}", 
                    string.Join(", ", _commands.Select(c => c.GetType().Name)));

                // In a group, "/help@another_bot" is meant for the other bot.
                if (CommandText.Parse(message.Text)?.Mention is { } mention &&
                    !await _botIdentity.IsMentionedAsync(mention, cancellationToken))
                {
                    _logger.LogInformation("CommandHandler: The command is addressed to another bot. Skipping.");
                    return;
                }

                var matchingCommands = _commands.Where(c => c.CanExecute(message)).ToList();
                _logger.LogInformation("CommandHandler: Found {Count} matching commands: {Commands}", 
                    matchingCommands.Count, 
                    string.Join(", ", matchingCommands.Select(c => c.GetType().Name)));

                var commandToExecute = matchingCommands.FirstOrDefault();

                if (commandToExecute != null)
                {
                    _logger.LogInformation("CommandHandler: Executing command {CommandType} for user {UserId}",
                        commandToExecute.GetType().Name, userId);

                    await commandToExecute.Execute(message, cancellationToken);

                    _logger.LogInformation("CommandHandler: Command {CommandType} executed successfully for user {UserId}",
                        commandToExecute.GetType().Name, userId);
                }
                else
                {
                    _logger.LogWarning("CommandHandler: No command found for a message from user {UserId}", userId);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "CommandHandler: Error executing a command for user {UserId}", userId);
                throw;
            }
        }
    }
}