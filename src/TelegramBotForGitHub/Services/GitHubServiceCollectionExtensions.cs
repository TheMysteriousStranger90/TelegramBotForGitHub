using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;

namespace TelegramBotForGitHub.Services;

public static class GitHubServiceCollectionExtensions
{
    /// <summary>
    /// GitHubAuthService deliberately does not use this client: a retry would spend a one-time code or refresh token.
    /// </summary>
    public static IHttpClientBuilder AddGitHubApiClient(this IServiceCollection services)
    {
        var builder = services.AddHttpClient<GitHubApiClient>();
        builder.AddStandardResilienceHandler(options =>
        {
            options.Retry.Delay = TimeSpan.FromMilliseconds(500);

            // Retrying does not help against a rate limit, it only makes the user wait.
            options.Retry.ShouldHandle = args => ValueTask.FromResult(
                HttpClientResiliencePredicates.IsTransient(args.Outcome) &&
                args.Outcome.Result?.StatusCode != HttpStatusCode.TooManyRequests);
        });

        return builder;
    }
}
