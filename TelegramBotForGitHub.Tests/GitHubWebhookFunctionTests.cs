using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TelegramBotForGitHub.Functions;
using TelegramBotForGitHub.Models;
using TelegramBotForGitHub.Services.Interfaces;
using TelegramBotForGitHub.Tests.TestSupport;

namespace TelegramBotForGitHub.Tests;

public sealed class GitHubWebhookFunctionTests
{
    private const string SignatureHeader = "X-Hub-Signature-256";
    private const string EventHeader = "X-GitHub-Event";
    private const string RepositoryUrl = "https://github.com/octocat/hello";
    private const string Body = $$"""{"repository":{"html_url":"{{RepositoryUrl}}"},"title":"Привет 🚀"}""";

    private readonly Mock<IDbService> _db = new();

    public GitHubWebhookFunctionTests() =>
        _db.Setup(d => d.GetSubscriptionsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new List<ChatSubscription>());

    [Fact]
    public async Task Run_WithValidSignature_ProcessesTheEvent()
    {
        // Act
        var status = await RunAsync(Body, Sign(Body), "push");

        // Assert
        Assert.Equal(HttpStatusCode.OK, status);
        _db.Verify(d => d.GetSubscriptionsAsync(RepositoryUrl, It.IsAny<CancellationToken>()), Times.Once);
    }

    public static TheoryData<string> InvalidSignatures =>
    [
        "",
        "sha256=",
        "sha256=not-hex",
        "sha256=00",
        "sha256=" + new string('0', 64),
        Sign(Body + " "),
        Sign(Body, "another-secret"),
        Sign(Body)["sha256=".Length..],
        Sign(Body).Replace("sha256=", "sha1=")
    ];

    [Theory]
    [MemberData(nameof(InvalidSignatures))]
    public async Task Run_WithInvalidSignature_AnswersUnauthorized(string signature)
    {
        // Act
        var status = await RunAsync(Body, signature, "push");

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, status);
        Assert.Empty(_db.Invocations);
    }

    [Fact]
    public async Task Run_WithoutSignatureHeader_AnswersUnauthorized()
    {
        // Act
        var status = await RunAsync(Body, signature: null, "push");

        // Assert
        Assert.Equal(HttpStatusCode.Unauthorized, status);
        Assert.Empty(_db.Invocations);
    }

    [Fact]
    public async Task Run_WithoutEventHeader_AnswersBadRequest()
    {
        // Act
        var status = await RunAsync(Body, Sign(Body), eventType: null);

        // Assert
        Assert.Equal(HttpStatusCode.BadRequest, status);
        Assert.Empty(_db.Invocations);
    }

    private async Task<HttpStatusCode> RunAsync(string body, string? signature, string? eventType)
    {
        var request = new FakeHttpRequestData("POST", "https://bot.example/api/webhook/github", body);
        if (signature is not null)
        {
            request.Headers.Add(SignatureHeader, signature);
        }

        if (eventType is not null)
        {
            request.Headers.Add(EventHeader, eventType);
        }

        var function = new GitHubWebhookFunction(
            NullLogger<GitHubWebhookFunction>.Instance,
            _db.Object,
            Mock.Of<ITelegramService>(),
            TestOptions.GitHub,
            Mock.Of<IHostApplicationLifetime>());

        return (await function.Run(request)).StatusCode;
    }

    private static string Sign(string body, string? secret = null)
    {
        var key = Encoding.UTF8.GetBytes(secret ?? TestOptions.GitHub.Value.WebhookSecret);
        return "sha256=" + Convert.ToHexStringLower(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(body)));
    }
}
