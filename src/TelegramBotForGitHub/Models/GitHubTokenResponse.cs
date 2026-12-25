using Newtonsoft.Json;

namespace TelegramBotForGitHub.Models;

/// <summary>Answer of GitHub's token endpoint. A failure also comes with status 200 and only Error is set.</summary>
public sealed class GitHubTokenResponse
{
    [JsonProperty("access_token")]
    public string? AccessToken { get; set; }

    [JsonProperty("expires_in")]
    public int? ExpiresIn { get; set; }

    [JsonProperty("refresh_token")]
    public string? RefreshToken { get; set; }

    [JsonProperty("refresh_token_expires_in")]
    public int? RefreshTokenExpiresIn { get; set; }

    [JsonProperty("token_type")]
    public string? TokenType { get; set; }

    [JsonProperty("scope")]
    public string? Scope { get; set; }

    [JsonProperty("error")]
    public string? Error { get; set; }
}
