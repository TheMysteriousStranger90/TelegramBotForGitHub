using System.Net;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using TelegramBotForGitHub.Commands.Core;
using TelegramBotForGitHub.Commands.GitHubCommands;
using TelegramBotForGitHub.Models;
using TelegramBotForGitHub.Services;
using TelegramBotForGitHub.Services.Interfaces;
using TelegramBotForGitHub.Tests.TestSupport;

namespace TelegramBotForGitHub.Tests;

public sealed class GitHubCommandsTests
{
    private const string NastyText = "<b>Fix</b> _under_ *star* `code` [x](y) & \"q\"";

    private readonly TelegramBotRecorder _bot = new();
    private readonly Mock<IGitHubAuthService> _auth = new();
    private readonly List<HttpRequestMessage> _requests = [];
    private Func<HttpRequestMessage, HttpResponseMessage> _respond = _ => Json(Array.Empty<object>());

    [Fact]
    public async Task MyCommands_WhenNotConnected_PointToAuth()
    {
        foreach (var command in MyCommands())
        {
            // Act
            _bot.Sent.Clear();
            await ExecuteAsync(command, "/x");

            // Assert
            Assert.Contains("/auth", Assert.Single(_bot.Sent).Text);
        }

        Assert.Empty(_requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "/auth")]
    [InlineData(HttpStatusCode.TooManyRequests, "limit")]
    [InlineData(HttpStatusCode.BadGateway, "not responding")]
    public async Task MyCommands_WhenGitHubFails_ExplainWhy(HttpStatusCode status, string expected)
    {
        Connect();
        _respond = _ => new HttpResponseMessage(status);
        foreach (var command in MyCommands())
        {
            // Act
            _bot.Sent.Clear();
            await ExecuteAsync(command, "/x");

            // Assert
            Assert.Contains(expected, Assert.Single(_bot.Sent).Text);
        }
    }

    [Fact]
    public async Task Profile_WithSpecialCharacters_ShowsThemAsTyped()
    {
        // Arrange
        Connect();
        _respond = _ => Json(new
        {
            login = "octo_cat", name = NastyText, bio = "a.b-c | <x>", public_repos = 28, followers = 17, following = 24,
            html_url = "https://github.com/octo_cat"
        });

        // Act
        await ExecuteAsync(new ProfileCommand(_bot.Client, _auth.Object, Client()), "/profile");

        // Assert
        var text = PlainText(Assert.Single(_bot.Sent));
        Assert.Contains(NastyText, text);
        Assert.Contains("a.b-c | <x>", text);
        Assert.DoesNotContain("\\", text);
        Assert.Contains("28", text);
    }

    [Fact]
    public async Task MyRepos_WithMissingFields_StillShowsTheRepository()
    {
        // Arrange
        Connect();
        _respond = _ => Json(new object[]
        {
            new { full_name = "me/secret", html_url = "https://github.com/me/secret", @private = true, description = (string?)null, language = (string?)null, stargazers_count = 1, forks_count = 2, updated_at = "2026-01-02T00:00:00Z" },
            new { full_name = "me/open", html_url = "https://github.com/me/open", @private = false, description = NastyText, language = "C#", stargazers_count = 3, forks_count = 4, updated_at = "2026-01-03T00:00:00Z" }
        });

        // Act
        await ExecuteAsync(new MyReposCommand(_bot.Client, _auth.Object, Client()), "/myrepos");

        // Assert
        var text = PlainText(Assert.Single(_bot.Sent));
        Assert.Contains("me/secret 🔒", text);
        Assert.Contains("me/open 🌐", text);
        Assert.Contains(NastyText, text);
        Assert.Contains("C# ⭐3 🍴4 · 2026-01-03", text);
    }

    [Fact]
    public async Task MyIssues_AsksForIssuesOnly()
    {
        // Arrange
        Connect();
        _respond = _ => Search(1, Issue(7));

        // Act
        await ExecuteAsync(new MyIssuesCommand(_bot.Client, _auth.Object, Client()), "/myissues");

        // Assert
        Assert.Equal("is:issue is:open assignee:@me", Query(Assert.Single(_requests)));
        var text = PlainText(Assert.Single(_bot.Sent));
        Assert.Contains(NastyText, text);
        Assert.Contains("octo/hello_world#7 by ghost", text);
    }

    [Fact]
    public async Task MyPullRequests_WithNothingOpen_SaysSo()
    {
        // Arrange
        Connect();
        _respond = _ => Search(0);

        // Act
        await ExecuteAsync(new MyPullRequestsCommand(_bot.Client, _auth.Object, Client()), "/mypullrequests");

        // Assert
        Assert.Equal("is:pull-request is:open involves:@me", Query(Assert.Single(_requests)));
        Assert.Contains("No open pull requests", Assert.Single(_bot.Sent).Text);
    }

    [Theory]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    public async Task MyNotifications_WhenGitHubAppsAreNotAllowed_LinksToTheInbox(HttpStatusCode status)
    {
        // Arrange
        Connect();
        _respond = _ => new HttpResponseMessage(status);

        // Act
        await ExecuteAsync(new MyNotificationsCommand(_bot.Client, _auth.Object, Client()), "/mynotifications");

        // Assert
        var reply = Assert.Single(_bot.Sent);
        Assert.Contains("GitHub Apps", reply.Text);
        Assert.Contains("https://github.com/notifications", reply.Text);
    }

    [Theory]
    [InlineData("https://api.github.com/repos/o/r/pulls/3", "https://github.com/o/r/pull/3")]
    [InlineData("https://api.github.com/repos/o/r/issues/4", "https://github.com/o/r/issues/4")]
    [InlineData("https://api.github.com/repos/o/r/commits/abc", "https://github.com/o/r/commit/abc")]
    [InlineData("https://api.github.com/repos/o/r/releases/99", "https://github.com/o/r")]
    [InlineData(null, "https://github.com/o/r")]
    public async Task MyNotifications_LinksToThePageNotToTheApi(string? apiUrl, string expected)
    {
        // Arrange
        Connect();
        _respond = _ => Json(new[]
        {
            new
            {
                reason = "mention", updated_at = "2026-01-02T00:00:00Z",
                subject = new { title = NastyText, type = "PullRequest", url = apiUrl },
                repository = new { full_name = "o/r", html_url = "https://github.com/o/r" }
            }
        });

        // Act
        await ExecuteAsync(new MyNotificationsCommand(_bot.Client, _auth.Object, Client()), "/mynotifications");

        // Assert
        Assert.Contains($"href=\"{expected}\"", Assert.Single(_bot.Sent).Text);
    }

    [Theory]
    [InlineData("/x")]
    [InlineData("/x   ")]
    [InlineData("/x octo cat")]
    [InlineData("/x octocat+repo:secret/x")]
    [InlineData("/x ../orgs/x")]
    [InlineData("/x -leading")]
    [InlineData("/x юзер")]
    [InlineData("/x aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    public async Task UserCommands_WithInvalidName_ShowUsageAndCallNothing(string text)
    {
        foreach (var command in UserCommands())
        {
            // Act
            _bot.Sent.Clear();
            await ExecuteAsync(command, text);

            // Assert
            Assert.Contains("octocat", PlainText(Assert.Single(_bot.Sent)));
        }

        Assert.Empty(_requests);
    }

    [Theory]
    [InlineData("/x @octocat")]
    [InlineData("/x\noctocat")]
    [InlineData("/x  octocat ")]
    public async Task UserRepos_AcceptsUsualSpellings(string text)
    {
        // Act
        await ExecuteAsync(new UserReposCommand(_bot.Client, _auth.Object, Client()), text);

        // Assert
        Assert.StartsWith("/users/octocat/repos", Assert.Single(_requests).RequestUri!.PathAndQuery);
    }

    [Fact]
    public async Task UserCommands_SearchPublicDataOnly()
    {
        // Arrange
        Connect();
        _respond = _ => Search(1, Issue(1));

        // Act
        await ExecuteAsync(new UserIssuesCommand(_bot.Client, _auth.Object, Client()), "/x octocat");
        await ExecuteAsync(new UserPullRequestsCommand(_bot.Client, _auth.Object, Client()), "/x octocat");
        await ExecuteAsync(new UserNotificationsCommand(_bot.Client, _auth.Object, Client()), "/x octocat");

        // Assert
        Assert.Equal(
            [
                "is:issue is:open is:public author:octocat",
                "is:issue is:open is:public mentions:octocat",
                "is:pull-request is:open is:public author:octocat",
                "is:pull-request is:open is:public mentions:octocat"
            ],
            _requests.Select(Query).Order());
        Assert.All(_requests, request => Assert.Equal("Bearer ghu_token", request.Headers.Authorization?.ToString()));
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.UnprocessableEntity)]
    public async Task UserCommands_WithUnknownUser_SayThatItIsNotFound(HttpStatusCode status)
    {
        _respond = _ => new HttpResponseMessage(status);
        foreach (var command in UserCommands())
        {
            // Act
            _bot.Sent.Clear();
            await ExecuteAsync(command, "/x no-such-user");

            // Assert
            Assert.Contains("not found", Assert.Single(_bot.Sent).Text);
        }
    }

    [Fact]
    public async Task UserIssues_WithHundredsOfResults_ShowsFiftyAndLinksToTheRest()
    {
        // Arrange
        _respond = _ => Search(840, [.. Enumerable.Range(1, 50).Select(Issue)]);

        // Act
        await ExecuteAsync(new UserIssuesCommand(_bot.Client, _auth.Object, Client()), "/x octocat");

        // Assert
        Assert.InRange(_bot.Sent.Count, 2, 10);
        var texts = _bot.Sent.Select(PlainText).ToList();
        Assert.All(Enumerable.Range(1, 50), i => Assert.Single(texts, text => text.Contains($"hello_world#{i} ")));
        Assert.Contains("840", texts[0]);
        Assert.Contains("50", texts[^1]);
        Assert.Contains("href=\"https://github.com/search?q=", _bot.Sent[^1].Text);
    }

    private List<ICommand> MyCommands() =>
    [
        new ProfileCommand(_bot.Client, _auth.Object, Client()),
        new MyReposCommand(_bot.Client, _auth.Object, Client()),
        new MyIssuesCommand(_bot.Client, _auth.Object, Client()),
        new MyPullRequestsCommand(_bot.Client, _auth.Object, Client()),
        new MyNotificationsCommand(_bot.Client, _auth.Object, Client())
    ];

    private List<ICommand> UserCommands() =>
    [
        new UserReposCommand(_bot.Client, _auth.Object, Client()),
        new UserIssuesCommand(_bot.Client, _auth.Object, Client()),
        new UserPullRequestsCommand(_bot.Client, _auth.Object, Client()),
        new UserNotificationsCommand(_bot.Client, _auth.Object, Client())
    ];

    private void Connect() =>
        _auth.Setup(a => a.GetUserTokenAsync(5, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GitHubOAuthToken { UserId = 5, AccessToken = "ghu_token" });

    private GitHubApiClient Client() =>
        new(
            new HttpClient(new StubHttpMessageHandler(request =>
            {
                lock (_requests)
                {
                    _requests.Add(request);
                }

                return _respond(request);
            })),
            NullLogger<GitHubApiClient>.Instance);

    private static Task ExecuteAsync(ICommand command, string text) =>
        command.Execute(
            new Message
            {
                Text = text,
                Chat = new Chat { Id = 5, Type = ChatType.Private },
                From = new User { Id = 5, FirstName = "Bohdan" }
            },
            TestContext.Current.CancellationToken);

    private static object Issue(int number) =>
        new
        {
            number,
            title = NastyText,
            html_url = $"https://github.com/octo/hello_world/issues/{number}",
            repository_url = "https://api.github.com/repos/octo/hello_world",
            user = (object?)null,
            updated_at = "2026-01-02T00:00:00Z"
        };

    private static HttpResponseMessage Search(int total, params object[] items) =>
        Json(new { total_count = total, items });

    private static HttpResponseMessage Json(object body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(JsonSerializer.Serialize(body)) };

    private static string Query(HttpRequestMessage request) =>
        System.Web.HttpUtility.ParseQueryString(request.RequestUri!.Query)["q"]!;

    /// <summary>What the user sees. Fails when the HTML is broken, as Telegram would.</summary>
    private static string PlainText(Telegram.Bot.Requests.SendMessageRequest message)
    {
        Assert.Equal(ParseMode.Html, message.ParseMode);
        Assert.InRange(message.Text.Length, 1, 4096);
        return XDocument.Parse($"<r>{message.Text}</r>", LoadOptions.PreserveWhitespace).Root!.Value;
    }
}
