using Newtonsoft.Json;

namespace TelegramBotForGitHub.Models;

/// <summary>Webhook event: someone forked the repository.</summary>
public sealed class GitHubForkEvent
{
    [JsonProperty("forkee")]
    public GitHubRepository? Forkee { get; set; }

    [JsonProperty("repository")]
    public GitHubRepository? Repository { get; set; }

    [JsonProperty("sender")]
    public GitHubUserProfile? Sender { get; set; }
}
