namespace TelegramBotForGitHub.Models;

/// <summary>An issue or a pull request in a search result from the GitHub REST API.</summary>
/// <param name="User">Null when the author's account no longer exists.</param>
public sealed record GitHubIssueSummary(
    int Number,
    string Title,
    string HtmlUrl,
    string RepositoryUrl,
    GitHubIssueSummary.Author? User,
    DateTimeOffset UpdatedAt)
{
    public string RepositoryName => RepositoryUrl.Replace("https://api.github.com/repos/", string.Empty);

    public sealed record Author(string Login);
}
