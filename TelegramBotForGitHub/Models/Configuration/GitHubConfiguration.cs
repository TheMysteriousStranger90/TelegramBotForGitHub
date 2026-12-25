using System.ComponentModel.DataAnnotations;

namespace TelegramBotForGitHub.Models.Configuration;

public sealed class GitHubConfiguration
{
    public const string SectionName = "GitHub";

    [Required]
    public string ClientId { get; set; } = string.Empty;

    [Required]
    public string ClientSecret { get; set; } = string.Empty;

    [Required]
    public string WebhookSecret { get; set; } = string.Empty;
}
