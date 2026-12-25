using System.Text;
using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using TelegramBotForGitHub.Commands.Core;

namespace TelegramBotForGitHub.Commands.GitHubCommands;

public class StartCommand : TextBasedCommand
{
    protected override string Pattern => "start";
    private readonly ITelegramBotClient _telegramClient;

    public StartCommand(ITelegramBotClient telegramClient)
    {
        _telegramClient = telegramClient;
    }

    public override async Task Execute(Message message, CancellationToken cancellationToken)
    {
        var welcomeMessage = new StringBuilder()
            .AppendLine("🚀 <b>Welcome to GitHub Bot!</b>")
            .AppendLine()
            .AppendLine($"Hi {TelegramHtml.Escape(message.From?.FirstName ?? "there")}! I'm your GitHub assistant.")
            .AppendLine()
            .AppendLine("<b>Quick Start:</b>")
            .AppendLine("1. Use /auth to authorize with GitHub")
            .AppendLine("2. Use /myrepos to list your repositories")
            .AppendLine("3. Use /subscribe owner/repo to subscribe to repo events")
            .AppendLine()
            .AppendLine("<b>Core Commands:</b>")
            .AppendLine("• /help - Show help message")
            .AppendLine("• /status - Show connection status")
            .AppendLine("• /auth - Authorize with GitHub")
            .AppendLine("• /logout - Logout from GitHub")
            .AppendLine("• /profile - Show your GitHub profile")
            .AppendLine("• /myrepos - List your repositories")
            .AppendLine("• /subrepos - List subscribed repositories")
            .AppendLine("• /subscribe &lt;repo&gt; - Subscribe to repository notifications (e.g., microsoft/dotnet)")
            .AppendLine("• /unsubscribe &lt;repo&gt; - Unsubscribe from repository notifications")
            .AppendLine()
            .AppendLine("<b>Issue & PR Commands:</b>")
            .AppendLine("• /myissues - Show your open issues")
            .AppendLine("• /mypullrequests - Show your open pull requests")
            .AppendLine("• /mynotifications - Show your GitHub notifications")
            .AppendLine()
            .AppendLine("<b>Other User’s Info:</b>")
            .AppendLine("• /userrepos &lt;username&gt; - List another user’s repositories")
            .AppendLine("• /userissues &lt;username&gt; - Show a user’s open issues")
            .AppendLine("• /userpullrequests &lt;username&gt; - Show a user’s open pull requests")
            .AppendLine("• /usernotifications &lt;username&gt; - Show mentions and notifications for a user")
            .AppendLine()
            .AppendLine("<b>Repository Events:</b>")
            .AppendLine(
                "We support issues, pull requests, pushes, releases, stars, forks, and CI/CD status updates.")
            .AppendLine()
            .AppendLine("Let’s get started! 🎉")
            .ToString();

        await _telegramClient.SendMessage(
            chatId: message.Chat.Id,
            text: welcomeMessage,
            parseMode: ParseMode.Html,
            cancellationToken: cancellationToken);
    }
}