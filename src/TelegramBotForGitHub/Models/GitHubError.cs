namespace TelegramBotForGitHub.Models;

/// <summary>Why GitHub did not return the data.</summary>
public enum GitHubError
{
    /// <summary>The token no longer works.</summary>
    Unauthorized,

    /// <summary>The token works, but it has no access to this data.</summary>
    Forbidden,

    NotFound,

    /// <summary>GitHub did not accept the query. For a search it also means an unknown user.</summary>
    Invalid,

    RateLimited,

    /// <summary>GitHub did not answer, or the answer makes no sense.</summary>
    Unavailable
}
