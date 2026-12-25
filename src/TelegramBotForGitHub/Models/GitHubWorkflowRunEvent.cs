using Newtonsoft.Json;

namespace TelegramBotForGitHub.Models;

/// <summary>Webhook event about a run of a GitHub Actions workflow.</summary>
public sealed class GitHubWorkflowRunEvent
{
    [JsonProperty("action")]
    public string? Action { get; set; }

    [JsonProperty("workflow_run")]
    public GitHubWorkflowRun? WorkflowRun { get; set; }

    [JsonProperty("repository")]
    public GitHubRepository? Repository { get; set; }

    [JsonProperty("sender")]
    public GitHubUserProfile? Sender { get; set; }
}
