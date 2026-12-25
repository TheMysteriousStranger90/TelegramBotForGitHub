using Azure;
using Azure.Data.Tables;

namespace TelegramBotForGitHub.Models;

/// <summary>The state itself is the row key, so a callback finds and deletes its row directly.</summary>
public class GitHubAuthStateEntity : ITableEntity
{
    public const string Partition = "GitHubAuthState";

    public string PartitionKey { get; set; } = Partition;
    public string RowKey { get; set; } = string.Empty;
    public DateTimeOffset? Timestamp { get; set; }
    public ETag ETag { get; set; }

    public long UserId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }

    public static GitHubAuthStateEntity FromGitHubAuthState(GitHubAuthState authState)
    {
        return new GitHubAuthStateEntity
        {
            RowKey = authState.State,
            UserId = authState.UserId,
            CreatedAt = authState.CreatedAt,
            ExpiresAt = authState.ExpiresAt
        };
    }

    public GitHubAuthState ToGitHubAuthState()
    {
        return new GitHubAuthState
        {
            State = RowKey,
            UserId = UserId,
            CreatedAt = CreatedAt,
            ExpiresAt = ExpiresAt
        };
    }
}
