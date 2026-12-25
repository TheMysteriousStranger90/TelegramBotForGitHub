using Microsoft.Extensions.Logging;
using Telegram.Bot;
using Telegram.Bot.Types;
using TelegramBotForGitHub.Commands.Core;
using TelegramBotForGitHub.Services.Interfaces;

namespace TelegramBotForGitHub.Services
{
    public class TelegramService : ITelegramService
    {
        private readonly ITelegramBotClient _botClient;
        private readonly ILogger<TelegramService> _logger;
        private readonly CommandHandler _commandHandler;

        public TelegramService(ITelegramBotClient botClient, ILogger<TelegramService> logger, CommandHandler commandHandler)
        {
            _botClient = botClient;
            _logger = logger;
            _commandHandler = commandHandler;
        }

        public async Task HandleUpdateAsync(Message message, CancellationToken cancellationToken)
        {
            try
            {
                _logger.LogInformation("TelegramService: Processing message from user {UserId}",
                    message.From?.Id);
                
                if (message.Text != null)
                {
                    _logger.LogInformation("TelegramService: Message text is not null, calling command handler");
                    await _commandHandler.Execute(message, cancellationToken);
                    _logger.LogInformation("TelegramService: Command handler executed successfully");
                }
                else
                {
                    _logger.LogInformation("TelegramService: Received non-text message from user {UserId}", message.From?.Id);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "TelegramService: Error handling update for user {UserId}", message.From?.Id);
                
                try
                {
                    await _botClient.SendMessage(message.Chat.Id, 
                        "Sorry, I encountered an error while processing your message. Please try again later.", cancellationToken: cancellationToken);
                }
                catch (Exception sendEx)
                {
                    _logger.LogError(sendEx, "TelegramService: Failed to send error message to user {UserId}", message.From?.Id);
                }
                
                throw;
            }
        }

        public async Task SendNotificationAsync(long chatId, string message, CancellationToken cancellationToken)
        {
            try
            {
                await _botClient.SendMessage(
                    chatId,
                    message,
                    parseMode: Telegram.Bot.Types.Enums.ParseMode.Html,
                    linkPreviewOptions: new LinkPreviewOptions { IsDisabled = true },
                    cancellationToken: cancellationToken);
                _logger.LogInformation("Notification sent to chat {ChatId}", chatId);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error sending notification to chat {ChatId}", chatId);
                throw;
            }
        }
    }
}
