namespace TelegramBotForGitHub.Models;

/// <summary>Either Value or Error is set.</summary>
public sealed record GitHubResult<T>(T? Value, GitHubError? Error) where T : class;
