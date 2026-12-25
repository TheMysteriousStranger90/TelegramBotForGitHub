namespace TelegramBotForGitHub.Models;

/// <summary>GitHub webhook events that a chat can subscribe to.</summary>
public static class GitHubEvents
{
    public const string Push = "push";
    public const string PullRequest = "pull_request";
    public const string Issues = "issues";

    public static IReadOnlyList<string> Supported { get; } = [Push, PullRequest, Issues];

    public static string Describe(string eventName) => eventName switch
    {
        Push => "🔄 Push",
        PullRequest => "🔀 Pull requests",
        Issues => "🐛 Issues",
        _ => eventName
    };
}
