namespace TelegramBotForGitHub.Models;

public class GitHubOAuthToken
{
    public long UserId { get; set; }

    public string AccessToken { get; set; } = string.Empty;

    /// <summary>Null when the GitHub App issues tokens that never expire.</summary>
    public string? RefreshToken { get; set; }

    public string TokenType { get; set; } = "bearer";

    public string Scope { get; set; } = string.Empty;

    public DateTime CreatedAt { get; set; }

    public DateTime? ExpiresAt { get; set; }

    public DateTime? RefreshTokenExpiresAt { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>Version of the stored row. Lets a writer notice that someone else changed it.</summary>
    public string? Version { get; set; }
}
