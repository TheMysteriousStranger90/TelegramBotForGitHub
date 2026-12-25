using System.ComponentModel.DataAnnotations;

namespace TelegramBotForGitHub.Models.Configuration;

public sealed class TelegramConfiguration
{
    public const string SectionName = "Telegram";

    [Required]
    public string Token { get; set; } = string.Empty;
}
