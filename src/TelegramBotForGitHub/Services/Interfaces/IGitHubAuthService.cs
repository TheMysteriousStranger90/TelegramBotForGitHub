using TelegramBotForGitHub.Models;

namespace TelegramBotForGitHub.Services.Interfaces;

public interface IGitHubAuthService
{
    Task<string> GetAuthorizationUrl(long userId, CancellationToken cancellationToken);
    Task<GitHubOAuthToken?> ExchangeCodeForTokenAsync(string code, string state, CancellationToken cancellationToken);
    Task<GitHubUserProfile?> GetUserProfileAsync(string accessToken, CancellationToken cancellationToken);
    Task<bool> IsUserAuthorizedAsync(long userId, CancellationToken cancellationToken);

    /// <summary>Returns a token that works now, refreshing it when needed. Null means the user must run /auth.</summary>
    Task<GitHubOAuthToken?> GetUserTokenAsync(long userId, CancellationToken cancellationToken);
    Task<LogoutResult> LogoutUserAsync(long userId, CancellationToken cancellationToken);
}