using System.Text;
using Newtonsoft.Json;
using TelegramBotForGitHub.Commands.Core;
using TelegramBotForGitHub.Models;

namespace TelegramBotForGitHub.Services;

/// <summary>Turns a GitHub webhook payload into an HTML message.</summary>
public static class GitHubNotificationFormatter
{
    private const int MaxTitleLength = 200;
    private const int MaxNameLength = 100;
    private const int MaxCommits = 3;

    /// <summary>Returns null when the event is not worth a message, for example a label added to an issue.</summary>
    /// <exception cref="JsonException">The payload does not match the event.</exception>
    public static string? Format(string eventType, string payload) => eventType switch
    {
        GitHubEvents.Push => FormatPush(Read<GitHubPushEvent>(payload)),
        GitHubEvents.PullRequest => FormatPullRequest(Read<GitHubPullRequestEvent>(payload)),
        GitHubEvents.Issues => FormatIssue(Read<GitHubIssueEvent>(payload)),
        GitHubEvents.Star => FormatStar(Read<GitHubStarEvent>(payload)),
        GitHubEvents.Fork => FormatFork(Read<GitHubForkEvent>(payload)),
        GitHubEvents.Release => FormatRelease(Read<GitHubReleaseEvent>(payload)),
        GitHubEvents.WorkflowRun => FormatWorkflowRun(Read<GitHubWorkflowRunEvent>(payload)),
        _ => null
    };

    private static string FormatPush(GitHubPushEvent push)
    {
        var gitRef = push.Ref ?? string.Empty;
        var isTag = gitRef.StartsWith("refs/tags/", StringComparison.Ordinal);
        var name = gitRef.Replace("refs/heads/", string.Empty).Replace("refs/tags/", string.Empty);
        var kind = isTag ? "Tag" : "Branch";
        var commits = push.Commits ?? [];
        var title = push switch
        {
            { Deleted: true } => $"🗑️ {kind} deleted",
            _ when isTag => "🏷️ Tag created",
            { Created: true } when commits.Count == 0 => "🌱 Branch created",
            _ => "📤 New push"
        };

        var message = new MessageBuilder(title, push.Repository)
            .Line(isTag ? "🏷️ Tag" : "🌿 Branch", name)
            .Line("👤 By", push.Pusher?.Name ?? push.Sender?.Login);
        if (push.Deleted || commits.Count == 0)
        {
            return message.ToString();
        }

        message.Line("📝 Commits", commits.Count.ToString());

        // GitHub lists the oldest commit first.
        foreach (var commit in commits.TakeLast(MaxCommits))
        {
            var id = commit.Id is { Length: > 7 } fullId ? fullId[..7] : commit.Id;
            var text = commit.Message?.Split('\n')[0];
            message.Raw($"• {TelegramHtml.Code(id)} {Shorten(text, MaxNameLength)}");
        }

        return message.Link("View changes", push.Compare).ToString();
    }

    private static string? FormatPullRequest(GitHubPullRequestEvent pullRequestEvent)
    {
        if (pullRequestEvent.PullRequest is not { } pullRequest)
        {
            return null;
        }

        // A merge is not an action of its own: GitHub sends "closed" with a flag.
        var title = pullRequestEvent.Action switch
        {
            "opened" => "🟢 Pull request opened",
            "reopened" => "🟡 Pull request reopened",
            "ready_for_review" => "🟢 Pull request ready for review",
            "closed" when pullRequest.Merged == true => "🟣 Pull request merged",
            "closed" => "🔴 Pull request closed",
            _ => null
        };
        if (title is null)
        {
            return null;
        }

        var branches = pullRequest is { Head.Ref: { } head, Base.Ref: { } target }
            ? $"{TelegramHtml.Truncate(head, MaxNameLength)} → {TelegramHtml.Truncate(target, MaxNameLength)}"
            : null;

        return new MessageBuilder(title, pullRequestEvent.Repository)
            .Heading($"#{pullRequest.Number} {TelegramHtml.Truncate(pullRequest.Title, MaxTitleLength)}")
            .Line("👤 Author", pullRequest.User?.Login)
            .Line("🌿 Branch", branches, maxLength: 2 * MaxNameLength + 3)
            .Link("View pull request", pullRequest.HtmlUrl)
            .ToString();
    }

    private static string? FormatIssue(GitHubIssueEvent issueEvent)
    {
        var title = issueEvent.Action switch
        {
            "opened" => "🆕 Issue opened",
            "closed" => "✅ Issue closed",
            "reopened" => "🔄 Issue reopened",
            _ => null
        };
        if (title is null || issueEvent.Issue is not { } issue)
        {
            return null;
        }

        return new MessageBuilder(title, issueEvent.Repository)
            .Heading($"#{issue.Number} {TelegramHtml.Truncate(issue.Title, MaxTitleLength)}")
            .Line("👤 Author", issue.User?.Login)
            .Line("🏷️ Labels", issue.Labels is { Count: > 0 } labels ? string.Join(", ", labels.Select(label => label.Name)) : null, MaxTitleLength)
            .Link("View issue", issue.HtmlUrl)
            .ToString();
    }

    private static string? FormatStar(GitHubStarEvent star) =>
        star.Action == "created"
            ? new MessageBuilder("⭐ New star", star.Repository)
                .Line("👤 From", star.Sender?.Login)
                .Line("🌟 Total", star.Repository?.StargazersCount.ToString())
                .ToString()
            : null;

    private static string FormatFork(GitHubForkEvent fork) =>
        new MessageBuilder("🍴 New fork", fork.Repository)
            .Line("👤 By", fork.Sender?.Login)
            .Link(fork.Forkee?.FullName ?? "View fork", fork.Forkee?.HtmlUrl)
            .ToString();

    private static string? FormatRelease(GitHubReleaseEvent releaseEvent)
    {
        if (releaseEvent is not { Action: "published", Release: { } release })
        {
            return null;
        }

        var title = release.Prerelease ? "🧪 Pre-release published" : "🚀 Release published";
        var name = string.IsNullOrWhiteSpace(release.Name) ? release.TagName : release.Name;

        return new MessageBuilder(title, releaseEvent.Repository)
            .Heading(TelegramHtml.Truncate(name, MaxTitleLength))
            .Line("🏷️ Tag", release.TagName == name ? null : release.TagName)
            .Line("👤 Author", release.Author?.Login)
            .Link("View release", release.HtmlUrl)
            .ToString();
    }

    private static string? FormatWorkflowRun(GitHubWorkflowRunEvent runEvent)
    {
        if (runEvent is not { Action: "completed", WorkflowRun: { } run })
        {
            return null;
        }

        var title = run.Conclusion switch
        {
            "success" => "✅ Workflow succeeded",
            "failure" or "startup_failure" => "❌ Workflow failed",
            "timed_out" => "❌ Workflow timed out",
            "cancelled" => "⚪ Workflow cancelled",
            "action_required" => "⚠️ Workflow needs approval",
            _ => null
        };
        if (title is null)
        {
            return null;
        }

        return new MessageBuilder(title, runEvent.Repository)
            .Heading($"{TelegramHtml.Truncate(run.Name ?? "Workflow", MaxNameLength)} #{run.RunNumber}")
            .Line("🌿 Branch", run.HeadBranch)
            .Line("👤 Started by", run.Actor?.Login)
            .Link("View run", run.HtmlUrl)
            .ToString();
    }

    private static T Read<T>(string payload) where T : class =>
        JsonConvert.DeserializeObject<T>(payload) ?? throw new JsonSerializationException("The payload is empty.");

    private static string Shorten(string? text, int maxLength) =>
        TelegramHtml.Escape(TelegramHtml.Truncate(text, maxLength));

    /// <summary>Escapes and shortens every value. Leaves out lines without a value.</summary>
    private sealed class MessageBuilder
    {
        private readonly StringBuilder _text = new();

        public MessageBuilder(string title, GitHubRepository? repository)
        {
            _text.Append(TelegramHtml.Bold(title));
            if (repository is { FullName: { } name, HtmlUrl: { } url })
            {
                Raw($"📂 {TelegramHtml.Link(name, url)}");
            }
        }

        public MessageBuilder Heading(string text) => Raw(TelegramHtml.Bold(text));

        public MessageBuilder Line(string label, string? value, int maxLength = MaxNameLength) =>
            string.IsNullOrWhiteSpace(value) ? this : Raw($"{label}: {Shorten(value, maxLength)}");

        public MessageBuilder Link(string text, string? url) =>
            string.IsNullOrEmpty(url) ? this : Raw($"\n🔗 {TelegramHtml.Link(text, url)}");

        public MessageBuilder Raw(string html)
        {
            _text.Append('\n').Append(html);
            return this;
        }

        public override string ToString() => _text.ToString();
    }
}
