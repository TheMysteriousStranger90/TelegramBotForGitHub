using System.Text.RegularExpressions;

namespace TelegramBotForGitHub.Commands.Core;

/// <summary>Reads "owner/repo" or a github.com address from a command.</summary>
internal static partial class RepositoryName
{
    /// <summary>Returns "owner/repo", or null when it cannot be a repository.</summary>
    public static string? Parse(string text)
    {
        var match = Pattern().Match(text);
        return match.Success && match.Groups["name"].Value is not ("." or "..")
            ? $"{match.Groups["owner"].Value}/{match.Groups["name"].Value}"
            : null;
    }

    [GeneratedRegex(@"^(https://github\.com/)?(?<owner>[A-Za-z0-9][A-Za-z0-9_-]{0,38})/(?<name>[A-Za-z0-9._-]{1,100}?)(\.git)?/?$")]
    private static partial Regex Pattern();
}
