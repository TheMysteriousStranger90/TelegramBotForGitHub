using Telegram.Bot;
using Telegram.Bot.Types;
using TelegramBotForGitHub.Commands.Core;

namespace TelegramBotForGitHub.Commands.GitHubCommands;

public class HelpCommand : TextBasedCommand
{
    protected override string Pattern => "help";

    private const string HelpMessage =
        @"📖 <b>GitHub Bot Commands:</b>

<b>Authentication:</b>
/auth - Authorize with GitHub
/logout - Logout from GitHub

<b>Info:</b>
/help - Show this help message
/start - Show welcome message
/status - Show connection status

<b>Profile:</b>
/profile - Show your GitHub profile
/myrepos - Show your GitHub repositories
/myissues - Show your GitHub issues
/mypullrequests - Show your GitHub pull requests
/mynotifications - Show your GitHub notifications

<b>Another User's Info:</b>
/userrepos &lt;username&gt; - Show user's repositories
/userissues &lt;username&gt; - Show user's issues
/userpullrequests &lt;username&gt; - Show user's pull requests
/usernotifications &lt;username&gt; - Show user's notifications

<b>Repository Management:</b>
/subrepos - List your subscribed repositories
/subscribe &lt;repo&gt; - Subscribe to repository notifications
/unsubscribe &lt;repo&gt; - Unsubscribe from repository
/subnotifications - List your subscribed notifications

<b>Examples:</b>
/subscribe microsoft/dotnet
/unsubscribe microsoft/dotnet

<b>Notification Types:</b>
• 🔄 Push events
• 🔀 Pull requests (opened, closed, merged)
• 🐛 Issues (opened, closed, reopened)
• ⭐ Stars and forks
• 🚀 Releases
• ✅ CI/CD status updates

<b>Tips:</b>
• Use /auth first to connect your GitHub account
• Subscribe to repositories to get real-time notifications
• Check /mynotifications regularly for updates";

    private readonly ITelegramBotClient _telegramClient;

    public HelpCommand(ITelegramBotClient telegramClient) => _telegramClient = telegramClient;

    public override async Task Execute(Message message, CancellationToken cancellationToken) =>
        await _telegramClient.SendMessage(
            chatId: message.Chat.Id,
            text: HelpMessage,
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Html,
            cancellationToken: cancellationToken);
}