namespace TelegramBotForGitHub.Models;

/// <summary>A sign-in link that was sent to a user. It works once and only for a short time.</summary>
public class GitHubAuthState
{
    public string State { get; set; } = string.Empty;

    public long UserId { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime ExpiresAt { get; set; }
}
