using Newtonsoft.Json;

namespace TelegramBotForGitHub.Models;

/// <summary>Webhook event about a release.</summary>
public sealed class GitHubReleaseEvent
{
    [JsonProperty("action")]
    public string? Action { get; set; }

    [JsonProperty("release")]
    public GitHubRelease? Release { get; set; }

    [JsonProperty("repository")]
    public GitHubRepository? Repository { get; set; }

    [JsonProperty("sender")]
    public GitHubUserProfile? Sender { get; set; }
}
