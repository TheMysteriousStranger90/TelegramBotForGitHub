using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using TelegramBotForGitHub.Models;
using TelegramBotForGitHub.Services;
using TelegramBotForGitHub.Tests.TestSupport;

namespace TelegramBotForGitHub.Tests;

public sealed class GitHubApiClientTests
{
    private readonly List<HttpRequestMessage> _requests = [];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task GetMyRepositoriesAsync_SendsTheTokenOnTheRequestOnly()
    {
        // Arrange
        var http = CreateHttpClient(_ => Json("[]"));
        var client = new GitHubApiClient(http, NullLogger<GitHubApiClient>.Instance);

        // Act
        await client.GetMyRepositoriesAsync("ghu_token", Token);

        // Assert
        var request = Assert.Single(_requests);
        Assert.Equal("Bearer ghu_token", request.Headers.Authorization?.ToString());
        Assert.Equal("TelegramBotForGitHub", request.Headers.UserAgent.ToString());
        Assert.Contains("per_page=50", request.RequestUri!.Query);
        Assert.Empty(http.DefaultRequestHeaders);
    }

    [Fact]
    public async Task GetUserRepositoriesAsync_WithNextPage_ReportsThatThereIsMore()
    {
        // Arrange
        var client = CreateClient(_ =>
        {
            var response = Json("""[{"full_name":"a/b","html_url":"https://github.com/a/b","stargazers_count":3,"private":false,"updated_at":"2026-01-02T03:04:05Z"}]""");
            response.Headers.Add("Link", "<https://api.github.com/user/1/repos?page=2>; rel=\"next\"");
            return response;
        });

        // Act
        var result = await client.GetUserRepositoriesAsync("a", accessToken: null, Token);

        // Assert
        Assert.True(result.Value!.HasMore);
        var repository = Assert.Single(result.Value.Items);
        Assert.Equal("a/b", repository.FullName);
        Assert.Equal(3, repository.StargazersCount);
        Assert.Null(repository.Description);
        Assert.Equal(new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero), repository.UpdatedAt);
        Assert.Null(Assert.Single(_requests).Headers.Authorization);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, null, null, GitHubError.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden, null, null, GitHubError.Forbidden)]
    [InlineData(HttpStatusCode.Forbidden, "X-RateLimit-Remaining", "10", GitHubError.Forbidden)]
    [InlineData(HttpStatusCode.Forbidden, "X-RateLimit-Remaining", "0", GitHubError.RateLimited)]
    [InlineData(HttpStatusCode.Forbidden, "Retry-After", "60", GitHubError.RateLimited)]
    [InlineData(HttpStatusCode.TooManyRequests, null, null, GitHubError.RateLimited)]
    [InlineData(HttpStatusCode.NotFound, null, null, GitHubError.NotFound)]
    [InlineData(HttpStatusCode.UnprocessableEntity, null, null, GitHubError.Invalid)]
    [InlineData(HttpStatusCode.BadGateway, null, null, GitHubError.Unavailable)]
    public async Task GetProfileAsync_WhenGitHubRefuses_ReturnsTheReason(
        HttpStatusCode status, string? header, string? value, GitHubError expected)
    {
        // Arrange
        var client = CreateClient(_ =>
        {
            var response = new HttpResponseMessage(status);
            if (header is not null)
            {
                response.Headers.Add(header, value);
            }

            return response;
        });

        // Act
        var result = await client.GetProfileAsync("token", Token);

        // Assert
        Assert.Null(result.Value);
        Assert.Equal(expected, result.Error);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("null")]
    public async Task GetProfileAsync_WithUnreadableAnswer_ReturnsUnavailable(string body)
    {
        // Act
        var result = await CreateClient(_ => Json(body)).GetProfileAsync("token", Token);

        // Assert
        Assert.Equal(GitHubError.Unavailable, result.Error);
    }

    [Fact]
    public async Task GetProfileAsync_WhenTheConnectionFails_ReturnsUnavailable()
    {
        // Act
        var result = await CreateClient(_ => throw new HttpRequestException("offline")).GetProfileAsync("token", Token);

        // Assert
        Assert.Equal(GitHubError.Unavailable, result.Error);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadGateway, 2)]
    [InlineData(HttpStatusCode.TooManyRequests, 1)]
    public async Task RegisteredClient_RetriesFailuresButNotTheRateLimit(HttpStatusCode firstAnswer, int expectedCalls)
    {
        // Arrange
        var services = new ServiceCollection().AddSingleton(typeof(ILogger<>), typeof(NullLogger<>));
        services.AddLogging();
        services.AddGitHubApiClient().ConfigurePrimaryHttpMessageHandler(() => new StubHttpMessageHandler(request =>
        {
            _requests.Add(request);
            return _requests.Count == 1 ? new HttpResponseMessage(firstAnswer) : Json("""{"login":"octocat"}""");
        }));
        await using var provider = services.BuildServiceProvider();

        // Act
        await provider.GetRequiredService<GitHubApiClient>().GetProfileAsync("token", Token);

        // Assert
        Assert.Equal(expectedCalls, _requests.Count);
    }

    private GitHubApiClient CreateClient(Func<HttpRequestMessage, HttpResponseMessage> respond) =>
        new(CreateHttpClient(respond), NullLogger<GitHubApiClient>.Instance);

    private HttpClient CreateHttpClient(Func<HttpRequestMessage, HttpResponseMessage> respond) =>
        new(new StubHttpMessageHandler(request =>
        {
            _requests.Add(request);
            return respond(request);
        }));

    private static HttpResponseMessage Json(string body) =>
        new(HttpStatusCode.OK) { Content = new StringContent(body) };
}
