using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Telegram.Bot.Types.Enums;
using TelegramBotForGitHub.Commands.Core;
using TelegramBotForGitHub.Functions;
using TelegramBotForGitHub.Models;
using TelegramBotForGitHub.Services;
using TelegramBotForGitHub.Services.Interfaces;
using TelegramBotForGitHub.Tests.TestSupport;

namespace TelegramBotForGitHub.Tests;

/// <summary>From a signed GitHub request to the message in the chat.</summary>
public sealed class GitHubNotificationTests
{
    private const string NastyText = "<b>Fix</b> _under_ & \"q\"";
    private const string RepositoryUrl = "https://github.com/octo/hello_world";

    private static readonly object Repository =
        new { name = "hello_world", full_name = "octo/hello_world", html_url = RepositoryUrl, stargazers_count = 42 };

    private static readonly object Sender = new { login = "octocat" };

    private readonly TelegramBotRecorder _bot = new();
    private readonly Mock<IDbService> _db = new();
    private readonly List<ChatSubscription> _subscriptions =
        [new() { ChatId = 5, RepositoryUrl = RepositoryUrl, Events = [.. GitHubEvents.Supported] }];

    private readonly List<NotificationLogEntity> _logged = [];

    public GitHubNotificationTests()
    {
        _db.Setup(d => d.GetSubscriptionsAsync(RepositoryUrl, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => _subscriptions);
        _db.Setup(d => d.LogNotificationEntityAsync(It.IsAny<NotificationLogEntity>(), It.IsAny<CancellationToken>()))
            .Callback((NotificationLogEntity entity, CancellationToken _) => _logged.Add(entity))
            .Returns(Task.CompletedTask);
    }

    [Fact]
    public async Task Push_NamesThePusherAndTheLatestCommits()
    {
        // Act
        var text = await ReceiveAsync("push", new
        {
            @ref = "refs/heads/feature/a_b",
            compare = "https://github.com/octo/hello_world/compare/a...b",
            pusher = new { name = "octocat", email = "octocat@example.com" },
            sender = Sender,
            repository = Repository,
            commits = Enumerable.Range(1, 5).Select(i => new { id = $"{i}234567890abcdef", message = $"{NastyText} {i}\n\nbody" })
        });

        // Assert
        Assert.Contains("octo/hello_world", text);
        Assert.Contains("octocat", text);
        Assert.Contains("feature/a_b", text);
        Assert.Contains("Commits: 5", text);
        Assert.Contains($"5234567 {NastyText} 5", text);
        Assert.DoesNotContain("1234567 ", text);
        Assert.DoesNotContain("body", text);
        Assert.DoesNotContain("@example.com", text);
        Assert.Contains("href=\"https://github.com/octo/hello_world/compare/a...b\"", _bot.Sent[0].Text);
    }

    [Theory]
    [InlineData("refs/heads/old", true, false, "Branch deleted", "old")]
    [InlineData("refs/heads/new", false, true, "Branch created", "new")]
    [InlineData("refs/tags/v1.0", false, true, "Tag created", "v1.0")]
    [InlineData("refs/tags/v1.0", true, false, "Tag deleted", "v1.0")]
    public async Task Push_WithoutCommits_SaysWhatHappened(
        string gitRef, bool deleted, bool created, string expected, string name)
    {
        // Act
        var text = await ReceiveAsync("push", new
        {
            @ref = gitRef, deleted, created, pusher = new { name = "octocat" }, repository = Repository, commits = Array.Empty<object>()
        });

        // Assert
        Assert.Contains(expected, text);
        Assert.Contains(name, text);
        Assert.DoesNotContain("Commits", text);
    }

    [Theory]
    [InlineData("opened", false, "🟢", "Pull request opened")]
    [InlineData("reopened", false, "🟡", "Pull request reopened")]
    [InlineData("ready_for_review", false, "🟢", "Pull request ready for review")]
    [InlineData("closed", false, "🔴", "Pull request closed")]
    [InlineData("closed", true, "🟣", "Pull request merged")]
    public async Task PullRequest_ShowsWhatHappened(string action, bool merged, string emoji, string title)
    {
        // Act
        var text = await ReceiveAsync("pull_request", PullRequest(action, merged));

        // Assert
        Assert.StartsWith($"{emoji} {title}", text);
        Assert.Contains($"#7 {NastyText}", text);
        Assert.Contains("dev → main", text);
        Assert.Contains("author", text);
    }

    [Theory]
    [InlineData("opened", "🆕 Issue opened")]
    [InlineData("closed", "✅ Issue closed")]
    [InlineData("reopened", "🔄 Issue reopened")]
    public async Task Issue_ShowsWhatHappened(string action, string title)
    {
        // Act
        var text = await ReceiveAsync("issues", Issue(action));

        // Assert
        Assert.StartsWith(title, text);
        Assert.Contains($"#9 {NastyText}", text);
        Assert.Contains("bug, help <wanted>", text);
    }

    [Fact]
    public async Task Star_ShowsWhoAndTheTotal()
    {
        // Act
        var text = await ReceiveAsync("star", new { action = "created", sender = Sender, repository = Repository });

        // Assert
        Assert.StartsWith("⭐ New star", text);
        Assert.Contains("octocat", text);
        Assert.Contains("42", text);
    }

    [Fact]
    public async Task Fork_LinksToTheFork()
    {
        // Act
        var text = await ReceiveAsync("fork", new
        {
            forkee = new { full_name = "octocat/hello_world", html_url = "https://github.com/octocat/hello_world" },
            sender = Sender,
            repository = Repository
        });

        // Assert
        Assert.StartsWith("🍴 New fork", text);
        Assert.Contains("octocat/hello_world", text);
    }

    [Theory]
    [InlineData(false, null, "🚀 Release published", "v1.2")]
    [InlineData(true, NastyText, "🧪 Pre-release published", NastyText)]
    public async Task Release_ShowsNameOrTag(bool prerelease, string? name, string title, string expected)
    {
        // Act
        var text = await ReceiveAsync("release", new
        {
            action = "published",
            release = new { tag_name = "v1.2", name, prerelease, html_url = "https://github.com/octo/hello_world/releases/tag/v1.2", author = Sender },
            sender = Sender,
            repository = Repository
        });

        // Assert
        Assert.StartsWith(title, text);
        Assert.Contains(expected, text);
        Assert.Equal(name is null, !text.Contains("Tag:"));
        Assert.Contains("v1.2", text);
    }

    [Theory]
    [InlineData("success", "✅ Workflow succeeded")]
    [InlineData("failure", "❌ Workflow failed")]
    [InlineData("timed_out", "❌ Workflow timed out")]
    [InlineData("cancelled", "⚪ Workflow cancelled")]
    [InlineData("action_required", "⚠️ Workflow needs approval")]
    public async Task WorkflowRun_ShowsTheResult(string conclusion, string title)
    {
        // Act
        var text = await ReceiveAsync("workflow_run", WorkflowRun("completed", conclusion));

        // Assert
        Assert.StartsWith(title, text);
        Assert.Contains("CI <build> #15", text);
        Assert.Contains("main", text);
    }

    [Fact]
    public async Task WorkflowRun_WithoutName_StillHasAHeading()
    {
        // Act
        var text = await ReceiveAsync(
            "workflow_run",
            new
            {
                action = "completed",
                workflow_run = new { name = (string?)null, run_number = 3, conclusion = "success" },
                repository = Repository
            });

        // Assert
        Assert.Contains("Workflow #3", text);
    }

    public static TheoryData<string, object> QuietEvents => new()
    {
        { "pull_request", PullRequest("synchronize", merged: false) },
        { "pull_request", PullRequest("labeled", merged: false) },
        { "issues", Issue("edited") },
        { "issues", Issue("labeled") },
        { "star", new { action = "deleted", sender = Sender, repository = Repository } },
        { "release", new { action = "created", release = new { tag_name = "v1" }, repository = Repository } },
        { "workflow_run", WorkflowRun("requested", null) },
        { "workflow_run", WorkflowRun("completed", "skipped") },
        { "watch", new { action = "started", sender = Sender, repository = Repository } },
        { "ping", new { zen = "Keep it simple.", repository = Repository } },
        { "ping", new { zen = "Sent to a GitHub App: there is no repository." } }
    };

    [Theory]
    [MemberData(nameof(QuietEvents), DisableDiscoveryEnumeration = true)]
    public async Task EventsThatHelpDoesNotPromise_AreAcceptedSilently(string eventType, object payload)
    {
        // Act
        var status = await PostAsync(eventType, JsonSerializer.Serialize(payload));

        // Assert
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Empty(_bot.Sent);
        Assert.Empty(_logged);
    }

    [Fact]
    public async Task Notification_GoesOnlyToChatsSubscribedToTheEvent()
    {
        // Arrange
        _subscriptions.Add(new ChatSubscription { ChatId = 6, RepositoryUrl = RepositoryUrl, Events = ["push"] });

        // Act
        await PostAsync("issues", JsonSerializer.Serialize(Issue("opened")));

        // Assert
        Assert.Equal(5, Assert.Single(_bot.Sent).ChatId!.Identifier);
    }

    [Fact]
    public async Task Notification_WhenOneChatFails_StillReachesTheOthers()
    {
        // Arrange
        _subscriptions.Add(new ChatSubscription { ChatId = 6, RepositoryUrl = RepositoryUrl, Events = ["issues"] });
        _bot.FailingChatId = 5;

        // Act
        var status = await PostAsync("issues", JsonSerializer.Serialize(Issue("opened")));

        // Assert
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(6, Assert.Single(_bot.Sent).ChatId!.Identifier);
        Assert.Equal([(5, false), (6, true)], _logged.Select(entry => (entry.ChatId, entry.Success)));
    }

    [Fact]
    public async Task Notification_WhenTheLogFails_StillReachesEveryoneOnce()
    {
        // Arrange
        _subscriptions.Add(new ChatSubscription { ChatId = 6, RepositoryUrl = RepositoryUrl, Events = ["issues"] });
        _db.Setup(d => d.LogNotificationEntityAsync(It.IsAny<NotificationLogEntity>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("storage is down"));

        // Act
        var status = await PostAsync("issues", JsonSerializer.Serialize(Issue("opened")));

        // Assert
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal([5L, 6L], _bot.Sent.Select(message => message.ChatId!.Identifier!.Value));
    }

    [Fact]
    public async Task Webhook_WhenSubscriptionsCannotBeRead_AnswersWithAnError()
    {
        // Arrange
        _db.Setup(d => d.GetSubscriptionsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("storage is down"));

        // Act
        var status = await PostAsync("issues", JsonSerializer.Serialize(Issue("opened")));

        // Assert: GitHub shows the delivery as failed, so it can be sent again
        Assert.Equal(HttpStatusCode.InternalServerError, status);
    }

    [Theory]
    [InlineData("payload=%7B%22action%22%3A%22opened%22%7D")]
    [InlineData("[]")]
    [InlineData("")]
    public async Task Webhook_WithBodyThatIsNotAJsonObject_AnswersBadRequest(string body) =>
        Assert.Equal(HttpStatusCode.BadRequest, await PostAsync("issues", body));

    [Fact]
    public async Task Notification_WithVeryLongTexts_FitsIntoOneMessage()
    {
        // Arrange
        var longText = string.Concat(Enumerable.Repeat("<&>\"", 2000));

        // Act
        await ReceiveAsync("push", new
        {
            @ref = "refs/heads/" + longText,
            pusher = new { name = longText },
            repository = Repository,
            commits = Enumerable.Range(1, 3).Select(i => new { id = "abc", message = longText })
        });

        // Assert
        Assert.InRange(_bot.Sent[0].Text.Length, 1, 4096);
    }

    private static object PullRequest(string action, bool merged) =>
        new
        {
            action,
            number = 7,
            pull_request = new
            {
                number = 7, title = NastyText, merged, html_url = $"{RepositoryUrl}/pull/7", user = new { login = "author" },
                head = new { @ref = "dev" }, @base = new { @ref = "main" }
            },
            sender = Sender,
            repository = Repository
        };

    private static object Issue(string action) =>
        new
        {
            action,
            issue = new
            {
                number = 9, title = NastyText, html_url = $"{RepositoryUrl}/issues/9", user = new { login = "author" },
                labels = new[] { new { name = "bug" }, new { name = "help <wanted>" } }
            },
            sender = Sender,
            repository = Repository
        };

    private static object WorkflowRun(string action, string? conclusion) =>
        new
        {
            action,
            workflow_run = new
            {
                name = "CI <build>", run_number = 15, conclusion, head_branch = "main", @event = "push",
                html_url = $"{RepositoryUrl}/actions/runs/1", actor = Sender
            },
            sender = Sender,
            repository = Repository
        };

    /// <summary>Returns the message as the user sees it. Fails when the HTML is broken, as Telegram would.</summary>
    private async Task<string> ReceiveAsync(string eventType, object payload)
    {
        Assert.Equal(HttpStatusCode.OK, await PostAsync(eventType, JsonSerializer.Serialize(payload)));
        var message = Assert.Single(_bot.Sent);
        Assert.Equal(ParseMode.Html, message.ParseMode);
        Assert.True(message.LinkPreviewOptions?.IsDisabled, "The preview of the repository is larger than the message.");
        Assert.True(Assert.Single(_logged).Success);
        return XDocument.Parse($"<r>{message.Text}</r>", LoadOptions.PreserveWhitespace).Root!.Value;
    }

    private async Task<HttpStatusCode> PostAsync(string eventType, string body)
    {
        var request = new FakeHttpRequestData("POST", "https://bot.example/api/webhook/github", body);
        var key = Encoding.UTF8.GetBytes(TestOptions.GitHub.Value.WebhookSecret);
        request.Headers.Add(
            "X-Hub-Signature-256",
            "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(body))));
        request.Headers.Add("X-GitHub-Event", eventType);
        var telegram = new TelegramService(
            _bot.Client,
            NullLogger<TelegramService>.Instance,
            new CommandHandler([], new BotIdentity(_bot.Client), NullLogger<CommandHandler>.Instance));
        var function = new GitHubWebhookFunction(
            NullLogger<GitHubWebhookFunction>.Instance, _db.Object, telegram, TestOptions.GitHub, Mock.Of<IHostApplicationLifetime>());

        return (await function.Run(request)).StatusCode;
    }
}
