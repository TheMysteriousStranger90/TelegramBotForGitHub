using Newtonsoft.Json;

namespace TelegramBotForGitHub.Models;

/// <summary>A release in a webhook event.</summary>
public sealed class GitHubRelease
{
    [JsonProperty("tag_name")]
    public string? TagName { get; set; }

    [JsonProperty("name")]
    public string? Name { get; set; }

    [JsonProperty("prerelease")]
    public bool Prerelease { get; set; }

    [JsonProperty("html_url")]
    public string? HtmlUrl { get; set; }

    [JsonProperty("author")]
    public GitHubUserProfile? Author { get; set; }
}
