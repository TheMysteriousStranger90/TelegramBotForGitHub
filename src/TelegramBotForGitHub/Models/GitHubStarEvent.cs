using Newtonsoft.Json;

namespace TelegramBotForGitHub.Models;

/// <summary>Webhook event: someone starred the repository, or took the star back.</summary>
public sealed class GitHubStarEvent
{
    [JsonProperty("action")]
    public string? Action { get; set; }

    [JsonProperty("repository")]
    public GitHubRepository? Repository { get; set; }

    [JsonProperty("sender")]
    public GitHubUserProfile? Sender { get; set; }
}
