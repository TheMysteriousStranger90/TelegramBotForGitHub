using Newtonsoft.Json;

namespace TelegramBotForGitHub.Models;

/// <summary>A run of a GitHub Actions workflow in a webhook event.</summary>
public sealed class GitHubWorkflowRun
{
    [JsonProperty("name")]
    public string? Name { get; set; }

    [JsonProperty("run_number")]
    public int RunNumber { get; set; }

    [JsonProperty("conclusion")]
    public string? Conclusion { get; set; }

    [JsonProperty("head_branch")]
    public string? HeadBranch { get; set; }

    [JsonProperty("html_url")]
    public string? HtmlUrl { get; set; }

    [JsonProperty("actor")]
    public GitHubUserProfile? Actor { get; set; }
}
