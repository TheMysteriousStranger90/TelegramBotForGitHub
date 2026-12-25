using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;

namespace TelegramBotForGitHub.Commands.Core;

public abstract class GitHubListCommand(ITelegramBotClient telegramClient) : TextBasedCommand
{
    protected async Task SendAsync(ChatId chatId, GitHubListing listing, CancellationToken cancellationToken)
    {
        foreach (var text in TelegramHtml.Paginate(listing.Title, listing.Items, listing.Footer))
        {
            await telegramClient.SendMessage(
                chatId,
                text,
                parseMode: ParseMode.Html,
                linkPreviewOptions: new LinkPreviewOptions { IsDisabled = true },
                cancellationToken: cancellationToken);
        }
    }
}
