namespace TelegramBotForGitHub.Models;

/// <summary>A repository in a list from the GitHub REST API.</summary>
public sealed record GitHubRepositorySummary(
    string FullName,
    string HtmlUrl,
    string? Description,
    string? Language,
    int StargazersCount,
    int ForksCount,
    bool Private,
    DateTimeOffset UpdatedAt);
