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

        public async Task<bool> IsUserAuthorizedAsync(long userId, CancellationToken cancellationToken)
        {
            try
            {
                _logger.LogInformation("Checking authorization for user {UserId}", userId);

                var token = await _dbService.GetGitHubTokenAsync(userId, cancellationToken);
                return token != null && token.IsActive;
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning("Timeout on auth check for user {UserId}", userId);
                return false;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error checking authorization for user {UserId}", userId);
                return false;
            }
        }

        public async Task<string> GetAuthorizationUrl(long userId, CancellationToken cancellationToken)
        {
            var state = Guid.NewGuid().ToString();
            var now = _timeProvider.GetUtcNow().UtcDateTime;
            var authState = new GitHubAuthState
            {
                Id = Guid.NewGuid().ToString(),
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

                var authState = await _dbService.GetAuthStateAsync(state, cancellationToken);
                if (authState == null)
                {
                    _logger.LogWarning("Auth state not found");
                    return null;
                }

                if (authState.IsUsed)
                {
                    _logger.LogWarning("Auth state already used for user {UserId}", authState.UserId);
                    return null;
                }

                if (authState.ExpiresAt < _timeProvider.GetUtcNow().UtcDateTime)
                {
                    _logger.LogWarning("Auth state expired for user {UserId}", authState.UserId);
                    return null;
                }

                authState.IsUsed = true;
                await _dbService.UpdateAuthStateAsync(authState, cancellationToken);

                var tokenRequest = new
                {
                    client_id = _gitHub.ClientId,
                    client_secret = _gitHub.ClientSecret,
                    code = code
                };

                var json = JsonConvert.SerializeObject(tokenRequest);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                _httpClient.DefaultRequestHeaders.Clear();
                _httpClient.DefaultRequestHeaders.Add("Accept", "application/json");
                _httpClient.DefaultRequestHeaders.Add("User-Agent", "TelegramBotForGitHub");

                var response = await _httpClient.PostAsync("https://github.com/login/oauth/access_token", content, cancellationToken);

                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogError("Failed to exchange code for token. Status: {StatusCode}", response.StatusCode);
                    return null;
                }

                var responseContent = await response.Content.ReadAsStringAsync(cancellationToken);
                var tokenResponse = JsonConvert.DeserializeObject<dynamic>(responseContent);

                if (tokenResponse?.access_token == null)
                {
                    // GitHub answers 200 with an error code here. The rest of the body may hold credentials.
                    string errorCode = tokenResponse?.error?.ToString() ?? "unknown";
                    _logger.LogError("No access token in the GitHub response. Error: {ErrorCode}", errorCode);
                    return null;
                }

                var token = new GitHubOAuthToken
                {
                    Id = Guid.NewGuid().ToString(),
                    UserId = authState.UserId,
                    AccessToken = tokenResponse.access_token,
                    TokenType = tokenResponse.token_type ?? "bearer",
                    Scope = tokenResponse.scope ?? string.Empty,
                    CreatedAt = _timeProvider.GetUtcNow().UtcDateTime
                };

                _logger.LogInformation("Token created for user {UserId} with scopes: {Scopes}", 
                    authState.UserId, token.Scope);

                await _dbService.CreateOrUpdateTokenAsync(token, cancellationToken);

                var grantedScopes = await GetTokenScopesAsync(token.AccessToken, cancellationToken);
                _logger.LogInformation("Verified token scopes for user {UserId}: {VerifiedScopes}", 
                    authState.UserId, string.Join(", ", grantedScopes));

                return token;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error exchanging code for token");
                return null;
            }
        }

        public async Task<string[]> GetTokenScopesAsync(string accessToken, CancellationToken cancellationToken)
        {
            try
            {
                _httpClient.DefaultRequestHeaders.Clear();
                _httpClient.DefaultRequestHeaders.Add("Authorization", $"Bearer {accessToken}");
                _httpClient.DefaultRequestHeaders.Add("User-Agent", "TelegramBotForGitHub");
                _httpClient.DefaultRequestHeaders.Add("Accept", "application/vnd.github+json");

                var response = await _httpClient.GetAsync("https://api.github.com/user", cancellationToken);

                if (response.Headers.TryGetValues("X-OAuth-Scopes", out var scopes))
                {
                    return scopes.First().Split(',').Select(s => s.Trim()).ToArray();
                }

                return Array.Empty<string>();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting token scopes");
                return Array.Empty<string>();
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
                return await _dbService.GetGitHubTokenAsync(userId, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting user token for {UserId}", userId);
                return null;
            }
        }

        public async Task LogoutUserAsync(long userId, CancellationToken cancellationToken)
        {
            try
            {
                await _dbService.DeactivateUserTokenAsync(userId, cancellationToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error logging out user {UserId}", userId);
                throw;
            }
        }
    }
}