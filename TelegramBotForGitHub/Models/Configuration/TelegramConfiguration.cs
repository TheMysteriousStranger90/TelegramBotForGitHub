using System.ComponentModel.DataAnnotations;

namespace TelegramBotForGitHub.Models.Configuration;

public sealed class TelegramConfiguration
{
    public const string SectionName = "Telegram";

    [Required]
    public string Token { get; set; } = string.Empty;

    /// <summary>Telegram sends it back with every update, which proves where the update came from.</summary>
    [Required]
    [RegularExpression("^[A-Za-z0-9_-]{32,256}$", ErrorMessage = "WebhookSecret must be 32-256 characters: A-Z, a-z, 0-9, _ and -.")]
    public string WebhookSecret { get; set; } = string.Empty;
}
