namespace TelegramBotForGitHub.Models;

/// <summary>GitHub webhook events that a chat can subscribe to.</summary>
public static class GitHubEvents
{
    public const string Push = "push";
    public const string PullRequest = "pull_request";
    public const string Issues = "issues";
    public const string Star = "star";
    public const string Fork = "fork";
    public const string Release = "release";
    public const string WorkflowRun = "workflow_run";

    /// <summary>Stands for every supported event in /subscribe.</summary>
    public const string All = "all";

    public static IReadOnlyList<string> Supported { get; } =
        [Push, PullRequest, Issues, Star, Fork, Release, WorkflowRun];

    /// <summary>What /subscribe without events means.</summary>
    public static IReadOnlyList<string> Default { get; } = [Push, PullRequest, Issues];

    public static string Describe(string eventName) => eventName switch
    {
        Push => "🔄 Push",
        PullRequest => "🔀 Pull requests",
        Issues => "🐛 Issues",
        Star => "⭐ Stars",
        Fork => "🍴 Forks",
        Release => "🚀 Releases",
        WorkflowRun => "⚙️ CI/CD",
        _ => eventName
    };
}
