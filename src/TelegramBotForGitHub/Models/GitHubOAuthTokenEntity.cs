using Azure;
using Azure.Data.Tables;

namespace TelegramBotForGitHub.Models;

/// <summary>AccessToken and RefreshToken hold encrypted values. Only TableStorageService can read them.</summary>
public class GitHubOAuthTokenEntity : ITableEntity
{
    public const string Partition = "GitHubOAuthToken";

    public string PartitionKey { get; set; } = Partition;
    public string RowKey { get; set; } = string.Empty;
    public DateTimeOffset? Timestamp { get; set; }
    public ETag ETag { get; set; }

    public long UserId { get; set; }
    public string AccessToken { get; set; } = string.Empty;
    public string? RefreshToken { get; set; }
    public string TokenType { get; set; } = "bearer";
    public string Scope { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; }
    public DateTime? ExpiresAt { get; set; }
    public DateTime? RefreshTokenExpiresAt { get; set; }
    public bool IsActive { get; set; } = true;

    public static GitHubOAuthTokenEntity FromGitHubOAuthToken(GitHubOAuthToken token, Func<string, string> encrypt)
    {
        return new GitHubOAuthTokenEntity
        {
            RowKey = token.UserId.ToString(),
            UserId = token.UserId,
            AccessToken = encrypt(token.AccessToken),
            RefreshToken = token.RefreshToken is null ? null : encrypt(token.RefreshToken),
            TokenType = token.TokenType,
            Scope = token.Scope,
            CreatedAt = token.CreatedAt,
            ExpiresAt = token.ExpiresAt,
            RefreshTokenExpiresAt = token.RefreshTokenExpiresAt,
            IsActive = token.IsActive
        };
    }

    public GitHubOAuthToken ToGitHubOAuthToken(Func<string, string> decrypt)
    {
        return new GitHubOAuthToken
        {
            UserId = UserId,
            AccessToken = decrypt(AccessToken),
            RefreshToken = RefreshToken is null ? null : decrypt(RefreshToken),
            TokenType = TokenType,
            Scope = Scope,
            CreatedAt = CreatedAt,
            ExpiresAt = ExpiresAt,
            RefreshTokenExpiresAt = RefreshTokenExpiresAt,
            IsActive = IsActive,
            Version = ETag.ToString()
        };
    }
}
