using TelegramBotForGitHub.Models;

namespace TelegramBotForGitHub.Commands.Core;

/// <summary>The answer of a list command, already in HTML.</summary>
public sealed record GitHubListing(string Title, IReadOnlyList<string> Items, string? Footer)
{
    public static GitHubListing Text(string html) => new(html, [], Footer: null);

    public static GitHubListing Create<T>(
        GitHubPage<T> page, string title, string emptyText, string allUrl, Func<T, string> format)
    {
        if (page.Items.Count == 0)
        {
            return Text(emptyText);
        }

        var count = page.TotalCount is { } total ? $": {total}" : string.Empty;
        var footer = page.HasMore
            ? $"Showing the {page.Items.Count} most recently updated. {TelegramHtml.Link("See all on GitHub", allUrl)}"
            : null;

        return new GitHubListing(TelegramHtml.Bold(title) + count, [.. page.Items.Select(format)], footer);
    }

    public static GitHubListing Error(GitHubError? error) => Text(Describe(error));

    public static string Describe(GitHubError? error) => error switch
    {
        GitHubError.Unauthorized => "🔐 GitHub no longer accepts the saved login. Send /logout and then /auth.",
        GitHubError.Forbidden => "⛔ GitHub denied access to this data.",
        GitHubError.NotFound or GitHubError.Invalid => "❌ Not found on GitHub.",
        GitHubError.RateLimited => "⏳ The GitHub request limit is reached. Please try again in a few minutes.",
        _ => "❌ GitHub is not responding. Please try again later."
    };

    public static string FormatRepository(GitHubRepositorySummary repository)
    {
        var description = string.IsNullOrWhiteSpace(repository.Description)
            ? string.Empty
            : "\n" + TelegramHtml.Italic(TelegramHtml.Truncate(repository.Description, 200));

        return $"• {TelegramHtml.Link(repository.FullName, repository.HtmlUrl)} {(repository.Private ? "🔒" : "🌐")}" +
               description +
               $"\n{TelegramHtml.Escape(repository.Language ?? "No language")} ⭐{repository.StargazersCount} " +
               $"🍴{repository.ForksCount} · {repository.UpdatedAt:yyyy-MM-dd}";
    }

    public static string FormatIssue(GitHubIssueSummary issue) =>
        $"• {TelegramHtml.Bold(TelegramHtml.Truncate(issue.Title, 200))}\n" +
        $"{TelegramHtml.Link($"{issue.RepositoryName}#{issue.Number}", issue.HtmlUrl)} " +
        $"by {TelegramHtml.Escape(issue.User?.Login ?? "ghost")} · {issue.UpdatedAt:yyyy-MM-dd}";

    /// <summary>The web page with the same search.</summary>
    public static string SearchUrl(string query, bool pullRequests) =>
        $"https://github.com/search?q={Uri.EscapeDataString(query)}&type={(pullRequests ? "pullrequests" : "issues")}";
}
