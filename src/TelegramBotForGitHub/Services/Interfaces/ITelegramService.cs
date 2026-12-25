using Telegram.Bot.Types;

namespace TelegramBotForGitHub.Services.Interfaces;

public interface ITelegramService
{
    Task SendNotificationAsync(long chatId, string message, CancellationToken cancellationToken);
    Task HandleUpdateAsync(Message message, CancellationToken cancellationToken);
}