using System.Text.RegularExpressions;

namespace TelegramBotForGitHub.Models;

/// <summary>An entry of the user's GitHub inbox.</summary>
public sealed partial record GitHubNotification(
    string Reason,
    DateTimeOffset UpdatedAt,
    GitHubNotification.NotificationSubject Subject,
    GitHubNotification.NotificationRepository Repository)
{
    /// <summary>GitHub gives only an API address. Falls back to the repository when it has no matching page.</summary>
    public string WebUrl
    {
        get
        {
            var match = SubjectUrl().Match(Subject.Url ?? string.Empty);
            if (!match.Success)
            {
                return Repository.HtmlUrl;
            }

            var page = match.Groups["kind"].Value switch
            {
                "pulls" => "pull",
                "commits" => "commit",
                var kind => kind
            };
            return $"https://github.com/{match.Groups["repository"].Value}/{page}/{match.Groups["id"].Value}";
        }
    }

    [GeneratedRegex("^https://api\\.github\\.com/repos/(?<repository>[^/]+/[^/]+)/(?<kind>pulls|issues|commits)/(?<id>[^/]+)$")]
    private static partial Regex SubjectUrl();

    public sealed record NotificationSubject(string Title, string Type, string? Url);

    public sealed record NotificationRepository(string FullName, string HtmlUrl);
}
