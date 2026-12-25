using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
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

public sealed class CancellationTests
{
    private readonly TelegramBotRecorder _bot = new();
    private readonly Mock<IGitHubAuthService> _auth = new();
    private readonly Mock<IDbService> _db = new();
    private readonly CancellationTokenSource _source = new();
    private readonly List<bool> _httpCallsSawCancellation = [];
    private bool _cancelDuringHttpCall;

    public static TheoryData<Type> AllCommands { get; } =
        [.. typeof(ICommand).Assembly.GetTypes().Where(type => type.IsAssignableTo(typeof(ICommand)) && !type.IsAbstract)];

    public CancellationTests()
    {
        _auth.Setup(a => a.GetUserTokenAsync(It.IsAny<long>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GitHubOAuthToken { AccessToken = "token" });
        _db.Setup(d => d.GetChatSubscriptionsAsync(It.IsAny<long>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
        _db.Setup(d => d.GetNotificationLogsAsync(It.IsAny<long>(), It.IsAny<CancellationToken>())).ReturnsAsync([]);
    }

    [Theory]
    [MemberData(nameof(AllCommands))]
    public async Task Execute_WithToken_PassesItToEveryDependency(Type commandType)
    {
        foreach (var (isAuthorized, argument) in new[] { (true, "octocat/hello"), (true, "octocat"), (false, "octocat/hello") })
        {
            // Arrange
            _auth.Setup(a => a.IsUserAuthorizedAsync(It.IsAny<long>(), It.IsAny<CancellationToken>()))
                .ReturnsAsync(isAuthorized);

            // Act
            await CreateCommand(commandType).Execute(CreateMessage(argument), _source.Token);
        }

        // Assert
        var tokens = _bot.Tokens
            .Concat(_auth.Invocations.Concat(_db.Invocations).SelectMany(call => call.Arguments.OfType<CancellationToken>()))
            .ToList();
        Assert.NotEmpty(_bot.Tokens);
        Assert.All(tokens, token => Assert.Equal(_source.Token, token));
    }

    [Fact]
    public async Task Execute_WhenCancelledDuringGitHubCall_CancelsTheCall()
    {
        // Arrange
        _auth.Setup(a => a.IsUserAuthorizedAsync(It.IsAny<long>(), It.IsAny<CancellationToken>())).ReturnsAsync(true);
        var commands = AllCommands
            .Select(row => row.Data)
            .Where(type => type.GetConstructors().Single().GetParameters().Any(p => p.ParameterType == typeof(GitHubApiClient)))
            .ToList();

        // Act
        _cancelDuringHttpCall = true;
        foreach (var command in commands)
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(
                () => CreateCommand(command).Execute(
                    CreateMessage(command == typeof(SubscribeCommand) ? "octocat/hello" : "octocat"), _source.Token));
        }

        // Assert
        Assert.Equal(10, commands.Count);
        Assert.True(_httpCallsSawCancellation.Count > 0);
        Assert.All(_httpCallsSawCancellation, Assert.True);
    }

    [Fact]
    public async Task ExchangeCodeForTokenAsync_WhenCancelledDuringGitHubCall_CancelsTheCall()
    {
        // Arrange
        _db.Setup(d => d.TakeAuthStateAsync("state", _source.Token))
            .ReturnsAsync(new GitHubAuthState { UserId = 5, State = "state", ExpiresAt = DateTime.UtcNow.AddMinutes(5) });
        var service = new GitHubAuthService(
            _db.Object,
            TestOptions.GitHub,
            TestOptions.Bot,
            TimeProvider.System,
            CreateHttpClient(),
            NullLogger<GitHubAuthService>.Instance);

        // Act
        _cancelDuringHttpCall = true;
        await service.ExchangeCodeForTokenAsync("code", "state", _source.Token);

        // Assert
        Assert.NotEmpty(_httpCallsSawCancellation);
        Assert.All(_httpCallsSawCancellation, Assert.True);
    }

    private ICommand CreateCommand(Type type)
    {
        var services = new ServiceCollection()
            .AddSingleton(_bot.Client)
            .AddSingleton(_auth.Object)
            .AddSingleton(_db.Object)
            .AddSingleton(TestOptions.Bot)
            .AddSingleton<BotIdentity>()
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddSingleton(new GitHubApiClient(CreateHttpClient(), NullLogger<GitHubApiClient>.Instance))
            .BuildServiceProvider();
        return (ICommand)ActivatorUtilities.CreateInstance(services, type);
    }

    /// <summary>Can cancel the caller's token in the middle of a call and records whether the call noticed.</summary>
    private HttpClient CreateHttpClient() =>
        new(new StubHttpMessageHandler((request, cancellationToken) =>
        {
            if (_cancelDuringHttpCall)
            {
                _source.Cancel();
                _httpCallsSawCancellation.Add(cancellationToken.IsCancellationRequested);
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(request.RequestUri!.AbsolutePath.StartsWith("/search") ? """{"items":[]}""" : "[]")
            };
        }));

    private static Message CreateMessage(string argument) =>
        new()
        {
            Text = $"/command {argument}",
            Chat = new Chat { Id = 5, Type = ChatType.Private },
            From = new User { Id = 5, FirstName = "Bohdan" }
        };
}
