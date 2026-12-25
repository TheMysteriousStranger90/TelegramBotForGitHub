namespace TelegramBotForGitHub.Models;

public sealed record GitHubIssueSearchResult(int TotalCount, IReadOnlyList<GitHubIssueSummary> Items);
