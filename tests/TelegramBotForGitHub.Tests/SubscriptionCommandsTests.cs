using System.Net;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;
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

public sealed class SubscriptionCommandsTests(AzuriteFixture azurite) : IAsyncLifetime
{
    private const long ChatId = 5;

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero));
    private readonly TelegramBotRecorder _bot = new();
    private readonly Mock<IGitHubAuthService> _auth = new();
    private readonly List<HttpRequestMessage> _requests = [];
    private HttpStatusCode _status = HttpStatusCode.OK;
    private string _officialName = "Octo-Org/Hello_World";
    private bool _isPrivate;
    private ServiceProvider _provider = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private IDbService Db => _provider.GetRequiredService<IDbService>();

    public async ValueTask InitializeAsync()
    {
        _provider = await azurite.StartStorageAsync("T" + Guid.NewGuid().ToString("N"), _time);
        SetConnected(true);
    }

    public ValueTask DisposeAsync() => _provider.DisposeAsync();

    [Theory]
    [InlineData("/subscribe octo-org/hello_world")]
    [InlineData("/subscribe OCTO-ORG/HELLO_WORLD")]
    [InlineData("/subscribe https://github.com/octo-org/hello_world")]
    [InlineData("/subscribe https://github.com/octo-org/hello_world.git")]
    [InlineData("/subscribe https://github.com/octo-org/hello_world/")]
    public async Task Subscribe_StoresTheOfficialNameAndWhoAsked(string text)
    {
        // Act
        var reply = await ExecuteAsync(Subscribe(), text);

        // Assert
        var stored = Assert.Single(await Db.GetSubscriptionsForRepositoryAsync("https://github.com/Octo-Org/Hello_World", Token));
        Assert.Equal((ChatId, 7L), (stored.ChatId, stored.UserId));
        Assert.Equal(["push", "pull_request", "issues"], stored.Events);
        Assert.Contains("Subscribed to Octo-Org/Hello_World", reply);
        Assert.Contains("pull_request", reply);
        Assert.Equal("Bearer ghu_token", Assert.Single(_requests).Headers.Authorization?.ToString());
    }

    [Theory]
    [InlineData("/subscribe")]
    [InlineData("/subscribe hello")]
    [InlineData("/subscribe a/b/c")]
    [InlineData("/subscribe a/..")]
    [InlineData("/subscribe a/b?x=1")]
    [InlineData("/subscribe юзер/репо")]
    [InlineData("/subscribe https://evil.example/a/b")]
    public async Task Subscribe_WithInvalidName_ShowsUsageAndCallsNothing(string text)
    {
        // Act
        var reply = await ExecuteAsync(Subscribe(), text);

        // Assert
        Assert.Contains("/subscribe owner/repo", reply);
        Assert.Contains("pull_request", reply);
        Assert.Empty(_requests);
        Assert.Empty(await Db.GetChatSubscriptionsAsync(ChatId, Token));
    }

    [Theory]
    [InlineData("/subscribe a/b issues,push", new[] { "push", "issues" })]
    [InlineData("/subscribe a/b PUSH , issues push", new[] { "push", "issues" })]
    public async Task Subscribe_WithEvents_StoresThem(string text, string[] expected)
    {
        // Act
        await ExecuteAsync(Subscribe(), text);

        // Assert
        Assert.Equal(expected, Assert.Single(await Db.GetChatSubscriptionsAsync(ChatId, Token)).Events);
    }

    [Theory]
    [InlineData("/subscribe a/b all")]
    [InlineData("/subscribe a/b push,ALL")]
    public async Task Subscribe_ToAll_StoresEveryEvent(string text)
    {
        // Act
        await ExecuteAsync(Subscribe(), text);

        // Assert
        Assert.Equal(
            ["push", "pull_request", "issues", "star", "fork", "release", "workflow_run"],
            Assert.Single(await Db.GetChatSubscriptionsAsync(ChatId, Token)).Events);
    }

    [Fact]
    public async Task Subscribe_WithUnknownEvent_NamesItAndStoresNothing()
    {
        // Act
        var reply = await ExecuteAsync(Subscribe(), "/subscribe a/b push,<deploy>");

        // Assert
        Assert.Contains("<deploy>", reply);
        Assert.Contains("push, pull_request, issues", reply);
        Assert.Empty(await Db.GetChatSubscriptionsAsync(ChatId, Token));
    }

    [Fact]
    public async Task Subscribe_WhenNotConnected_PointsToAuth()
    {
        // Arrange
        SetConnected(false);

        // Act
        var reply = await ExecuteAsync(Subscribe(), "/subscribe a/b");

        // Assert
        Assert.Contains("/auth", reply);
        Assert.Empty(_requests);
        Assert.Empty(await Db.GetChatSubscriptionsAsync(ChatId, Token));
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "no access")]
    [InlineData(HttpStatusCode.Forbidden, "no access")]
    [InlineData(HttpStatusCode.Unauthorized, "/auth")]
    [InlineData(HttpStatusCode.BadGateway, "not responding")]
    public async Task Subscribe_WithoutAccessToTheRepository_StoresNothing(HttpStatusCode status, string expected)
    {
        // Arrange
        _status = status;

        // Act
        var reply = await ExecuteAsync(Subscribe(), "/subscribe someone/private");

        // Assert
        Assert.Contains(expected, reply);
        Assert.Empty(await Db.GetChatSubscriptionsAsync(ChatId, Token));
    }

    [Fact]
    public async Task Subscribe_Twice_SaysThatNothingChanged()
    {
        // Arrange
        await ExecuteAsync(Subscribe(), "/subscribe a/b issues,push");

        // Act
        var reply = await ExecuteAsync(Subscribe(), "/subscribe A/B push,issues");

        // Assert
        Assert.Contains("already subscribed", reply);
        Assert.Single(await Db.GetChatSubscriptionsAsync(ChatId, Token));
    }

    [Fact]
    public async Task Subscribe_WithOldRowInAnotherCase_ReplacesItAndKeepsItsDate()
    {
        // Arrange
        await Db.CreateSubscriptionAsync(
            new ChatSubscription { ChatId = ChatId, UserId = 7, RepositoryUrl = "https://github.com/octo-org/hello_world", Events = ["push"] },
            Token);
        var createdAt = _time.GetUtcNow().UtcDateTime;
        _time.Advance(TimeSpan.FromDays(3));

        // Act
        var reply = await ExecuteAsync(Subscribe(), "/subscribe octo-org/hello_world");

        // Assert
        Assert.Contains("Updated subscription", reply);
        var stored = Assert.Single(await Db.GetChatSubscriptionsAsync(ChatId, Token));
        Assert.Equal("https://github.com/Octo-Org/Hello_World", stored.RepositoryUrl);
        Assert.Equal(createdAt, stored.CreatedAt);
        Assert.Equal(["push", "pull_request", "issues"], stored.Events);
    }

    [Theory]
    [InlineData(ChatType.Supergroup, true, true)]
    [InlineData(ChatType.Supergroup, false, false)]
    [InlineData(ChatType.Private, true, false)]
    public async Task Subscribe_ToPrivateRepositoryInGroup_WarnsWhoWillSeeIt(ChatType chatType, bool isPrivate, bool warns)
    {
        // Arrange
        _isPrivate = isPrivate;

        // Act
        var reply = await ExecuteAsync(Subscribe(), "/subscribe a/b", chatType);

        // Assert
        Assert.Equal(warns, reply.Contains("Everyone in this chat"));
    }

    [Fact]
    public async Task Unsubscribe_InAnotherCase_StopsNotificationsAndAllowsResubscribing()
    {
        // Arrange
        await ExecuteAsync(Subscribe(), "/subscribe octo-org/hello_world");

        // Act
        var first = await ExecuteAsync(Unsubscribe(), "/unsubscribe octo-org/HELLO_world");
        var second = await ExecuteAsync(Unsubscribe(), "/unsubscribe octo-org/HELLO_world");

        // Assert
        Assert.Contains("Unsubscribed from Octo-Org/Hello_World", first);
        Assert.Contains("not subscribed", second);
        Assert.Empty(await Db.GetSubscriptionsForRepositoryAsync("https://github.com/Octo-Org/Hello_World", Token));
        Assert.Contains("Subscribed to", await ExecuteAsync(Subscribe(), "/subscribe octo-org/hello_world"));
        Assert.True(Assert.Single(await Db.GetChatSubscriptionsAsync(ChatId, Token)).IsActive);
    }

    [Theory]
    [InlineData("/unsubscribe")]
    [InlineData("/unsubscribe <b>")]
    public async Task Unsubscribe_WithInvalidName_ShowsUsage(string text) =>
        Assert.Contains("/unsubscribe owner/repo", await ExecuteAsync(Unsubscribe(), text));

    [Fact]
    public async Task Unsubscribe_DoesNotTouchOtherChats()
    {
        // Arrange
        await Db.CreateSubscriptionAsync(
            new ChatSubscription { ChatId = 99, RepositoryUrl = "https://github.com/a/b", Events = ["push"] }, Token);

        // Act
        var reply = await ExecuteAsync(Unsubscribe(), "/unsubscribe a/b");

        // Assert
        Assert.Contains("not subscribed", reply);
        Assert.Single(await Db.GetSubscriptionsForRepositoryAsync("https://github.com/a/b", Token));
    }

    [Fact]
    public async Task SubRepos_ShowsActiveSubscriptionsOnly()
    {
        // Arrange
        await ExecuteAsync(Subscribe(), "/subscribe a/b push,pull_request");
        _officialName = "x/under_score_name";
        await ExecuteAsync(Subscribe(), "/subscribe x/under_score_name");
        await ExecuteAsync(Unsubscribe(), "/unsubscribe Octo-Org/Hello_World");

        // Act
        var reply = await ExecuteAsync(new SubReposCommand(_bot.Client, _auth.Object, Db), "/subrepos");

        // Assert
        Assert.Contains("x/under_score_name", reply);
        Assert.Contains("since 2026-01-15", reply);
        Assert.DoesNotContain("Hello_World", reply);
        Assert.Contains(": 1", reply);
    }

    [Fact]
    public async Task SubRepos_WhenNotConnected_PointsToAuth()
    {
        // Arrange
        SetConnected(false);

        // Act and assert
        Assert.Contains(
            "/auth",
            await ExecuteAsync(new SubReposCommand(_bot.Client, _auth.Object, Db), "/subrepos"));
    }

    [Fact]
    public async Task SubRepos_WithNothing_ExplainsHowToStart() =>
        Assert.Contains(
            "/subscribe owner/repo",
            await ExecuteAsync(new SubReposCommand(_bot.Client, _auth.Object, Db), "/subrepos"));

    [Fact]
    public async Task SubNotifications_ShowsTheLastTenAndMarksFailures()
    {
        // Arrange
        for (var i = 1; i <= 12; i++)
        {
            _time.Advance(TimeSpan.FromMinutes(1));
            await Db.LogNotificationEntityAsync(
                new NotificationLogEntity
                {
                    ChatId = ChatId, RepositoryUrl = $"https://github.com/a/repo_{i}", EventType = "pull_request", Success = i != 12
                },
                Token);
        }

        // Act
        var reply = await ExecuteAsync(new SubNotificationsCommand(_bot.Client, Db), "/subnotifications");

        // Assert
        var lines = reply.Split('\n').Where(line => line.Contains("a/repo_")).ToList();
        Assert.Equal(10, lines.Count);
        Assert.Contains("2026-01-15 12:12 UTC", lines[0]);
        Assert.Contains("a/repo_12", lines[0]);
        Assert.Contains("not delivered", lines[0]);
        Assert.DoesNotContain("not delivered", lines[1]);
    }

    private SubscribeCommand Subscribe() =>
        new(
            _bot.Client,
            Db,
            _auth.Object,
            new GitHubApiClient(
                new HttpClient(new StubHttpMessageHandler(request =>
                {
                    _requests.Add(request);
                    return new HttpResponseMessage(_status)
                    {
                        Content = new StringContent(JsonSerializer.Serialize(new
                        {
                            full_name = _officialName,
                            html_url = $"https://github.com/{_officialName}",
                            @private = _isPrivate,
                            updated_at = "2026-01-02T00:00:00Z"
                        }))
                    };
                })),
                NullLogger<GitHubApiClient>.Instance),
            TestOptions.Bot);

    private UnsubscribeCommand Unsubscribe() => new(_bot.Client, Db);

    private void SetConnected(bool isConnected)
    {
        _auth.Setup(a => a.IsUserAuthorizedAsync(7, It.IsAny<CancellationToken>())).ReturnsAsync(isConnected);
        _auth.Setup(a => a.GetUserTokenAsync(7, It.IsAny<CancellationToken>()))
            .ReturnsAsync(isConnected ? new GitHubOAuthToken { UserId = 7, AccessToken = "ghu_token" } : null);
    }

    /// <summary>Returns the reply as the user sees it. Fails when the HTML is broken, as Telegram would.</summary>
    private async Task<string> ExecuteAsync(ICommand command, string text, ChatType chatType = ChatType.Private)
    {
        _bot.Sent.Clear();
        await command.Execute(
            new Message
            {
                Text = text,
                Chat = new Chat { Id = ChatId, Type = chatType },
                From = new User { Id = 7, FirstName = "Bohdan" }
            },
            Token);

        var reply = Assert.Single(_bot.Sent);
        Assert.Equal(ParseMode.Html, reply.ParseMode);
        return XDocument.Parse($"<r>{reply.Text}</r>", LoadOptions.PreserveWhitespace).Root!.Value;
    }
}
