using Telegram.Bot;
using Telegram.Bot.Types;
using TelegramBotForGitHub.Commands.Core;
using TelegramBotForGitHub.Services;
using TelegramBotForGitHub.Services.Interfaces;

namespace TelegramBotForGitHub.Commands.GitHubCommands;

public class LogoutCommand : TextBasedCommand
{
    protected override string Pattern => "logout";

    private readonly ITelegramBotClient _telegramClient;
    private readonly IGitHubAuthService _authService;

    public LogoutCommand(ITelegramBotClient telegramClient, IGitHubAuthService authService)
    {
        _telegramClient = telegramClient;
        _authService = authService;
    }

    public override async Task Execute(Message message, CancellationToken cancellationToken)
    {
        var userId = message.From!.Id;

        var text = await _authService.LogoutUserAsync(userId, cancellationToken) switch
        {
            LogoutResult.Revoked =>
                """
                ✅ Successfully logged out!

                Your GitHub authorization has been revoked.
                Use /auth to login again when you're ready.

                Thank you for using TelegramBotForGitHub! 👋
                """,
            LogoutResult.NotConfirmed =>
                """
                ⚠️ The bot has deleted your GitHub token, but GitHub did not confirm that it is revoked.

                To be sure, revoke the access yourself: https://github.com/settings/apps/authorizations
                Use /auth to login again when you're ready.
                """,
            _ =>
                """
                ℹ️ You are not currently logged in to GitHub.

                Use /auth to authorize with GitHub.
                """
        };

        await _telegramClient.SendMessage(message.Chat.Id, text, cancellationToken: cancellationToken);
    }
}
