using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Options;
using TelegramBotForGitHub.Models.Configuration;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;
using TelegramBotForGitHub.Models;
using TelegramBotForGitHub.Services.Interfaces;

namespace TelegramBotForGitHub.Services
{
    public class GitHubAuthService : IGitHubAuthService
    {
        // Refresh a little early, so that the token does not expire in the middle of a command.
        private static readonly TimeSpan RefreshMargin = TimeSpan.FromMinutes(5);

        // GitHub accepts a refresh token once, so parallel commands must not use the same one.
        private static readonly SemaphoreSlim RefreshGate = new(1, 1);

        private readonly IDbService _dbService;
        private readonly GitHubConfiguration _gitHub;
        private readonly BotConfiguration _bot;
        private readonly TimeProvider _timeProvider;
        private readonly HttpClient _httpClient;
        private readonly ILogger<GitHubAuthService> _logger;

        public GitHubAuthService(
            IDbService cosmosDbService,
            IOptions<GitHubConfiguration> gitHubOptions,
            IOptions<BotConfiguration> botOptions,
            TimeProvider timeProvider,
            HttpClient httpClient,
            ILogger<GitHubAuthService> logger)
        {
            _dbService = cosmosDbService;
            _gitHub = gitHubOptions.Value;
            _bot = botOptions.Value;
            _timeProvider = timeProvider;
            _httpClient = httpClient;
            _logger = logger;
            _httpClient.Timeout = TimeSpan.FromSeconds(30);
        }

        public async Task<bool> IsUserAuthorizedAsync(long userId, CancellationToken cancellationToken) =>
            await GetUserTokenAsync(userId, cancellationToken) is not null;

        public async Task<string> GetAuthorizationUrl(long userId, CancellationToken cancellationToken)
        {
            var state = Guid.NewGuid().ToString();
            var now = _timeProvider.GetUtcNow().UtcDateTime;
            var authState = new GitHubAuthState
            {
                UserId = userId,
                State = state,
                CreatedAt = now,
                ExpiresAt = now.AddMinutes(10)
            };
            await _dbService.CreateAuthStateAsync(authState, cancellationToken);

            var redirectUri = $"{_bot.BaseUrl}/api/auth/github/callback";
            
            var scopes = new[]
            {
                "repo",           
                "read:notifications",  
                "user:email",     
                "read:user"      
            };
            
            var scope = string.Join(" ", scopes);
            
            var authUrl = $"https://github.com/login/oauth/authorize" +
                         $"?client_id={_gitHub.ClientId}" +
                         $"&redirect_uri={Uri.EscapeDataString(redirectUri)}" +
                         $"&scope={Uri.EscapeDataString(scope)}" +
                         $"&state={state}";

            _logger.LogInformation("Generated auth URL for user {UserId} with scopes: {Scopes}", userId, scope);
            return authUrl;
        }

        public async Task<GitHubOAuthToken?> ExchangeCodeForTokenAsync(string code, string state, CancellationToken cancellationToken)
        {
            try
            {
                _logger.LogInformation("Exchanging authorization code for a token");

                var authState = await _dbService.TakeAuthStateAsync(state, cancellationToken);
                if (authState == null)
                {
                    _logger.LogWarning("Auth state not found or already used");
                    return null;
                }

                if (authState.ExpiresAt < _timeProvider.GetUtcNow().UtcDateTime)
                {
                    _logger.LogWarning("Auth state expired for user {UserId}", authState.UserId);
                    return null;
                }

                var response = await RequestTokenAsync(
                    new
                    {
                        client_id = _gitHub.ClientId,
                        client_secret = _gitHub.ClientSecret,
                        code
                    },
                    cancellationToken);
                if (response?.AccessToken is null)
                {
                    return null;
                }

                var token = CreateToken(authState.UserId, response);

                // GitHub has already issued the token, so store it even if the app is stopping.
                await _dbService.CreateOrUpdateTokenAsync(token, CancellationToken.None);
                _logger.LogInformation("GitHub account connected for user {UserId}", authState.UserId);

                return token;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error exchanging code for token");
                return null;
            }
        }

        public async Task<GitHubUserProfile?> GetUserProfileAsync(string accessToken, CancellationToken cancellationToken)
        {
            try
            {
                _httpClient.DefaultRequestHeaders.Clear();
                _httpClient.DefaultRequestHeaders.Add("Authorization", $"Bearer {accessToken}");
                _httpClient.DefaultRequestHeaders.Add("User-Agent", "TelegramBotForGitHub");
                _httpClient.DefaultRequestHeaders.Add("Accept", "application/vnd.github+json");

                var response = await _httpClient.GetAsync("https://api.github.com/user", cancellationToken);

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogError("Failed to get user profile. Status: {StatusCode}", response.StatusCode);
                    return null;
                }

                var content = await response.Content.ReadAsStringAsync(cancellationToken);
                return JsonConvert.DeserializeObject<GitHubUserProfile>(content);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting user profile");
                return null;
            }
        }

        public async Task<GitHubOAuthToken?> GetUserTokenAsync(long userId, CancellationToken cancellationToken)
        {
            try
            {
                var token = await _dbService.GetGitHubTokenAsync(userId, cancellationToken);
                if (token is not { IsActive: true })
                {
                    return null;
                }

                if (IsFresh(token))
                {
                    return token;
                }

                await RefreshGate.WaitAsync(cancellationToken);
                try
                {
                    return await RefreshTokenAsync(userId, cancellationToken);
                }
                finally
                {
                    RefreshGate.Release();
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting user token for {UserId}", userId);
                return null;
            }
        }

        public async Task<LogoutResult> LogoutUserAsync(long userId, CancellationToken cancellationToken)
        {
            // An expired token cannot be revoked, but the one it is refreshed to can.
            var token = await GetUserTokenAsync(userId, cancellationToken);
            var isRevoked = token is not null && await RevokeTokenAsync(token.AccessToken, cancellationToken);
            var isDeleted = await _dbService.DeleteTokenAsync(userId, version: null, cancellationToken);

            if (isRevoked)
            {
                return LogoutResult.Revoked;
            }

            return isDeleted ? LogoutResult.NotConfirmed : LogoutResult.NotConnected;
        }

        /// <summary>Runs under RefreshGate. ETags cover the case when another instance does the same.</summary>
        private async Task<GitHubOAuthToken?> RefreshTokenAsync(long userId, CancellationToken cancellationToken)
        {
            // A command that held the gate before may have refreshed it already.
            var token = await _dbService.GetGitHubTokenAsync(userId, cancellationToken);
            if (token is not { IsActive: true })
            {
                return null;
            }

            if (IsFresh(token))
            {
                return token;
            }

            var now = _timeProvider.GetUtcNow().UtcDateTime;
            if (token.RefreshToken is null || token.RefreshTokenExpiresAt <= now)
            {
                _logger.LogInformation("The GitHub session of user {UserId} has expired", userId);
                await _dbService.DeleteTokenAsync(userId, token.Version, cancellationToken);
                return null;
            }

            var response = await RequestTokenAsync(
                new
                {
                    client_id = _gitHub.ClientId,
                    client_secret = _gitHub.ClientSecret,
                    grant_type = "refresh_token",
                    refresh_token = token.RefreshToken
                },
                cancellationToken);
            if (response?.AccessToken is null)
            {
                return await RecoverFromFailedRefreshAsync(token, response?.Error, cancellationToken);
            }

            var refreshed = CreateToken(userId, response);
            refreshed.Version = token.Version;

            // The old refresh token no longer works, so store the new one even if the app is stopping.
            if (await _dbService.ReplaceTokenAsync(refreshed, CancellationToken.None))
            {
                _logger.LogInformation("GitHub token refreshed for user {UserId}", userId);
                return refreshed;
            }

            // The user logged out or signed in again meanwhile. Nobody will use the new token.
            await RevokeTokenAsync(refreshed.AccessToken, CancellationToken.None);
            return await GetFreshStoredTokenAsync(userId, cancellationToken);
        }

        private async Task<GitHubOAuthToken?> RecoverFromFailedRefreshAsync(
            GitHubOAuthToken token,
            string? error,
            CancellationToken cancellationToken)
        {
            if (await GetFreshStoredTokenAsync(token.UserId, cancellationToken) is { } storedByOther)
            {
                return storedByOther;
            }

            if (error == "bad_refresh_token")
            {
                await _dbService.DeleteTokenAsync(token.UserId, token.Version, cancellationToken);
                return null;
            }

            // GitHub is unavailable. Keep the session: the next command tries again.
            return token.ExpiresAt > _timeProvider.GetUtcNow().UtcDateTime ? token : null;
        }

        private async Task<GitHubOAuthToken?> GetFreshStoredTokenAsync(long userId, CancellationToken cancellationToken) =>
            await _dbService.GetGitHubTokenAsync(userId, cancellationToken) is { IsActive: true } token && IsFresh(token)
                ? token
                : null;

        private bool IsFresh(GitHubOAuthToken token) =>
            token.ExpiresAt is null || token.ExpiresAt > _timeProvider.GetUtcNow().UtcDateTime + RefreshMargin;

        private GitHubOAuthToken CreateToken(long userId, GitHubTokenResponse response)
        {
            var now = _timeProvider.GetUtcNow().UtcDateTime;
            return new GitHubOAuthToken
            {
                UserId = userId,
                AccessToken = response.AccessToken!,
                RefreshToken = response.RefreshToken,
                TokenType = response.TokenType ?? "bearer",
                Scope = response.Scope ?? string.Empty,
                CreatedAt = now,
                ExpiresAt = response.ExpiresIn is { } seconds ? now.AddSeconds(seconds) : null,
                RefreshTokenExpiresAt = response.RefreshTokenExpiresIn is { } refreshSeconds
                    ? now.AddSeconds(refreshSeconds)
                    : null
            };
        }

        /// <summary>Returns null when GitHub cannot be reached. Never logs the body: it holds credentials.</summary>
        private async Task<GitHubTokenResponse?> RequestTokenAsync(object body, CancellationToken cancellationToken)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "https://github.com/login/oauth/access_token");
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
            request.Headers.UserAgent.ParseAdd("TelegramBotForGitHub");
            request.Content = CreateJsonContent(body);

            try
            {
                using var response = await _httpClient.SendAsync(request, cancellationToken);
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogError("GitHub token request failed. Status: {StatusCode}", response.StatusCode);
                    return null;
                }

                var result = JsonConvert.DeserializeObject<GitHubTokenResponse>(
                    await response.Content.ReadAsStringAsync(cancellationToken));
                if (result?.AccessToken is null)
                {
                    _logger.LogError(
                        "No access token in the GitHub response. Error: {ErrorCode}", result?.Error ?? "unknown");
                }

                return result;
            }
            catch (Exception ex) when (IsNetworkFailure(ex, cancellationToken))
            {
                _logger.LogError(ex, "GitHub token request failed");
                return null;
            }
        }

        private async Task<bool> RevokeTokenAsync(string accessToken, CancellationToken cancellationToken)
        {
            var credentials = Convert.ToBase64String(
                Encoding.UTF8.GetBytes($"{_gitHub.ClientId}:{_gitHub.ClientSecret}"));
            using var request = new HttpRequestMessage(
                HttpMethod.Delete, $"https://api.github.com/applications/{_gitHub.ClientId}/token");
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
            request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
            request.Headers.UserAgent.ParseAdd("TelegramBotForGitHub");
            request.Content = CreateJsonContent(new { access_token = accessToken });

            try
            {
                using var response = await _httpClient.SendAsync(request, cancellationToken);
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogWarning("GitHub did not revoke the token. Status: {StatusCode}", response.StatusCode);
                }

                return response.IsSuccessStatusCode;
            }
            catch (Exception ex) when (IsNetworkFailure(ex, cancellationToken))
            {
                _logger.LogWarning(ex, "GitHub did not revoke the token");
                return false;
            }
        }

        // HttpClient reports its own timeout as a cancellation.
        private static bool IsNetworkFailure(Exception ex, CancellationToken cancellationToken) =>
            ex is HttpRequestException || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested);

        private static StringContent CreateJsonContent(object body) =>
            new(JsonConvert.SerializeObject(body), Encoding.UTF8, "application/json");
    }
}
