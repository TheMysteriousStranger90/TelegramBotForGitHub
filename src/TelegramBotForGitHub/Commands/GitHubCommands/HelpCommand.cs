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
/usernotifications &lt;username&gt; - Show open mentions of the user

<b>Repository Management:</b>
/subrepos - List your subscribed repositories
/subscribe &lt;owner/repo&gt; [events] - Subscribe to repository notifications
/unsubscribe &lt;owner/repo&gt; - Unsubscribe from repository
/subnotifications - Show the latest notifications

<b>Examples:</b>
<code>/subscribe microsoft/dotnet</code>
<code>/subscribe microsoft/dotnet push,release</code>
<code>/subscribe microsoft/dotnet all</code>
<code>/unsubscribe microsoft/dotnet</code>

<b>Notification Types:</b>
• 🔄 <code>push</code> - commits, branches and tags
• 🔀 <code>pull_request</code> - opened, closed, merged
• 🐛 <code>issues</code> - opened, closed, reopened
• ⭐ <code>star</code> - new stars
• 🍴 <code>fork</code> - new forks
• 🚀 <code>release</code> - published releases
• ⚙️ <code>workflow_run</code> - results of GitHub Actions
Without a list you get push, pull_request and issues.

<b>Tips:</b>
• Use /auth first to connect your GitHub account
• Subscribe to repositories to get real-time notifications
• Private repositories need the bot's GitHub App installed";

    private readonly ITelegramBotClient _telegramClient;

    public HelpCommand(ITelegramBotClient telegramClient) => _telegramClient = telegramClient;

    public override async Task Execute(Message message, CancellationToken cancellationToken) =>
        await _telegramClient.SendMessage(
            chatId: message.Chat.Id,
            text: HelpMessage,
            parseMode: Telegram.Bot.Types.Enums.ParseMode.Html,
            cancellationToken: cancellationToken);
}