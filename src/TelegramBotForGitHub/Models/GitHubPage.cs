namespace TelegramBotForGitHub.Models;

/// <param name="Items">The most recently updated items.</param>
/// <param name="TotalCount">How many there are on GitHub, when GitHub tells it.</param>
/// <param name="HasMore">GitHub has more items than the page holds.</param>
public sealed record GitHubPage<T>(IReadOnlyList<T> Items, int? TotalCount, bool HasMore);
