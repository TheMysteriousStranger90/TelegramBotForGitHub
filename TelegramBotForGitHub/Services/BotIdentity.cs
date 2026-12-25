using Telegram.Bot;

namespace TelegramBotForGitHub.Services;

/// <summary>Knows the bot's own username. Asks Telegram once and keeps the answer.</summary>
public sealed class BotIdentity(ITelegramBotClient botClient)
{
    private string? _username;

    public async Task<bool> IsMentionedAsync(string mention, CancellationToken cancellationToken)
    {
        _username ??= (await botClient.GetMe(cancellationToken)).Username;
        return mention.Equals(_username, StringComparison.OrdinalIgnoreCase);
    }
}
