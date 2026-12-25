using System.ComponentModel.DataAnnotations;

namespace TelegramBotForGitHub.Models.Configuration;

public sealed class BotConfiguration
{
    /// <summary>Public URL of the bot, without a trailing slash.</summary>
    [Required, Url]
    public string BaseUrl { get; set; } = string.Empty;
}
