using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using Polly;
using TelegramBotForGitHub.Models;

namespace TelegramBotForGitHub.Services;

/// <summary>Reads data from the GitHub REST API. Expected failures come back as a <see cref="GitHubError"/>.</summary>
public sealed class GitHubApiClient(HttpClient httpClient, ILogger<GitHubApiClient> logger)
{
    /// <summary>How many items a list returns at most. The bot links to GitHub for the rest.</summary>
    public const int MaxItems = 50;

    private const string BaseUrl = "https://api.github.com";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    public async Task<GitHubResult<GitHubUserProfile>> GetProfileAsync(
        string accessToken, CancellationToken cancellationToken)
    {
        var (result, _) = await GetAsync<GitHubUserProfile>("/user", accessToken, cancellationToken);
        return result;
    }

    public Task<GitHubResult<GitHubPage<GitHubRepositorySummary>>> GetMyRepositoriesAsync(
        string accessToken, CancellationToken cancellationToken) =>
        GetPageAsync<GitHubRepositorySummary>(
            $"/user/repos?sort=updated&per_page={MaxItems}", accessToken, cancellationToken);

    /// <summary>Returns public repositories only, also with a token.</summary>
    public Task<GitHubResult<GitHubPage<GitHubRepositorySummary>>> GetUserRepositoriesAsync(
        string username, string? accessToken, CancellationToken cancellationToken) =>
        GetPageAsync<GitHubRepositorySummary>(
            $"/users/{Uri.EscapeDataString(username)}/repos?sort=updated&per_page={MaxItems}",
            accessToken,
            cancellationToken);

    /// <param name="fullName">owner/repo in any case. The result holds the official name.</param>
    public async Task<GitHubResult<GitHubRepositorySummary>> GetRepositoryAsync(
        string fullName, string accessToken, CancellationToken cancellationToken)
    {
        var (result, _) = await GetAsync<GitHubRepositorySummary>($"/repos/{fullName}", accessToken, cancellationToken);
        return result;
    }

    public Task<GitHubResult<GitHubPage<GitHubNotification>>> GetNotificationsAsync(
        string accessToken, CancellationToken cancellationToken) =>
        GetPageAsync<GitHubNotification>($"/notifications?per_page={MaxItems}", accessToken, cancellationToken);

    /// <param name="query">
    /// Must contain is:issue or is:pull-request: GitHub rejects a search for both with a GitHub App token.
    /// </param>
    public async Task<GitHubResult<GitHubPage<GitHubIssueSummary>>> SearchIssuesAsync(
        string query, string? accessToken, CancellationToken cancellationToken)
    {
        var (result, _) = await GetAsync<GitHubIssueSearchResult>(
            $"/search/issues?q={Uri.EscapeDataString(query)}&sort=updated&order=desc&per_page={MaxItems}",
            accessToken,
            cancellationToken);

        return result.Value is { } found
            ? new(new(found.Items, found.TotalCount, found.TotalCount > found.Items.Count), Error: null)
            : new(Value: null, result.Error);
    }

    private async Task<GitHubResult<GitHubPage<T>>> GetPageAsync<T>(
        string path, string? accessToken, CancellationToken cancellationToken)
    {
        var (result, hasMore) = await GetAsync<List<T>>(path, accessToken, cancellationToken);
        return result.Value is { } items
            ? new(new(items, TotalCount: null, hasMore), Error: null)
            : new(Value: null, result.Error);
    }

    private async Task<(GitHubResult<T> Result, bool HasMore)> GetAsync<T>(
        string path, string? accessToken, CancellationToken cancellationToken) where T : class
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, BaseUrl + path);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        request.Headers.UserAgent.ParseAdd("TelegramBotForGitHub");
        request.Headers.Add("X-GitHub-Api-Version", "2022-11-28");
        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        // The query may hold a username, so log only the path.
        var endpoint = path.Split('?')[0];
        try
        {
            using var response = await httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var error = GetError(response);
                logger.LogWarning(
                    "GitHub answered {StatusCode} for {Endpoint}: {Error}", (int)response.StatusCode, endpoint, error);
                return (new(Value: null, error), false);
            }

            await using var body = await response.Content.ReadAsStreamAsync(cancellationToken);
            var value = await JsonSerializer.DeserializeAsync<T>(body, JsonOptions, cancellationToken);
            return value is null ? (new(Value: null, GitHubError.Unavailable), false) : (new(value, Error: null), HasNextPage(response));
        }
        catch (Exception ex) when (IsFailedCall(ex, cancellationToken))
        {
            logger.LogError(ex, "GitHub request to {Endpoint} failed", endpoint);
            return (new(Value: null, GitHubError.Unavailable), false);
        }
    }

    private static GitHubError GetError(HttpResponseMessage response) => response.StatusCode switch
    {
        HttpStatusCode.Unauthorized => GitHubError.Unauthorized,
        HttpStatusCode.TooManyRequests => GitHubError.RateLimited,
        HttpStatusCode.Forbidden when IsRateLimited(response) => GitHubError.RateLimited,
        HttpStatusCode.Forbidden => GitHubError.Forbidden,
        HttpStatusCode.NotFound => GitHubError.NotFound,
        HttpStatusCode.UnprocessableEntity => GitHubError.Invalid,
        _ => GitHubError.Unavailable
    };

    // GitHub also uses 403 for its rate limits.
    private static bool IsRateLimited(HttpResponseMessage response) =>
        response.Headers.RetryAfter is not null ||
        (response.Headers.TryGetValues("X-RateLimit-Remaining", out var remaining) && remaining.First() == "0");

    private static bool HasNextPage(HttpResponseMessage response) =>
        response.Headers.TryGetValues("Link", out var links) && links.Any(link => link.Contains("rel=\"next\""));

    // ExecutionRejectedException: a timeout or an open circuit breaker of the resilience handler.
    // HttpClient reports its own timeout as a cancellation.
    private static bool IsFailedCall(Exception ex, CancellationToken cancellationToken) =>
        ex is HttpRequestException or JsonException or ExecutionRejectedException ||
        (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested);
}
