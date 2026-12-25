using Telegram.Bot;

namespace TelegramBotForGitHub.Services;

/// <summary>Knows the bot's own username. Asks Telegram once and keeps the answer.</summary>
public sealed class BotIdentity(ITelegramBotClient botClient)
{
    private string? _username;

    public async Task<string?> GetUsernameAsync(CancellationToken cancellationToken) =>
        _username ??= (await botClient.GetMe(cancellationToken)).Username;

    public async Task<bool> IsMentionedAsync(string mention, CancellationToken cancellationToken) =>
        mention.Equals(await GetUsernameAsync(cancellationToken), StringComparison.OrdinalIgnoreCase);
}
