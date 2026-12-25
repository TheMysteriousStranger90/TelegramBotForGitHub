namespace TelegramBotForGitHub.Services;

public enum LogoutResult
{
    /// <summary>There was nothing to log out from.</summary>
    NotConnected,

    /// <summary>GitHub revoked the token and the bot forgot it.</summary>
    Revoked,

    /// <summary>The bot forgot the token, but GitHub did not confirm that it is revoked.</summary>
    NotConfirmed
}
