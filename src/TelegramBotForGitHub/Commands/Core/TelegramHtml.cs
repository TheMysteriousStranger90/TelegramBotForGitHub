namespace TelegramBotForGitHub.Commands.Core;

/// <summary>Builds messages for ParseMode.Html. Text from users and from GitHub must go through these methods.</summary>
public static class TelegramHtml
{
    /// <summary>Telegram rejects longer messages.</summary>
    public const int MaxMessageLength = 4096;

    private const string Separator = "\n\n";

    // Not WebUtility.HtmlEncode: it also encodes every emoji, which makes the message several times longer.
    public static string Escape(string? text) =>
        (text ?? string.Empty)
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;")
            .Replace("\"", "&quot;");

    public static string Bold(string? text) => $"<b>{Escape(text)}</b>";

    public static string Italic(string? text) => $"<i>{Escape(text)}</i>";

    public static string Code(string? text) => $"<code>{Escape(text)}</code>";

    public static string Link(string? text, string url) => $"<a href=\"{Escape(url)}\">{Escape(text)}</a>";

    /// <summary>Puts the text on one line and shortens it. Call it before escaping, not after.</summary>
    public static string Truncate(string? text, int maxLength)
    {
        var line = (text ?? string.Empty).ReplaceLineEndings(" ").Trim();
        if (line.Length <= maxLength)
        {
            return line;
        }

        var end = maxLength - 1;
        if (char.IsHighSurrogate(line[end - 1]))
        {
            end--;
        }

        return line[..end] + "…";
    }

    /// <summary>Splits a list into as few messages as possible and never cuts an item, so the tags stay balanced.</summary>
    public static IReadOnlyList<string> Paginate(string title, IReadOnlyList<string> items, string? footer)
    {
        const int numberLength = 10; // " (99/99)" with a margin
        var limit = MaxMessageLength - title.Length - numberLength;
        List<string> blocks = footer is null ? [.. items] : [.. items, footer];
        List<string> pages = [];
        var page = string.Empty;

        foreach (var block in blocks)
        {
            if (page.Length > 0 && page.Length + Separator.Length + block.Length > limit)
            {
                pages.Add(page);
                page = string.Empty;
            }

            page += Separator + block;
        }

        pages.Add(page);

        return pages.Count == 1
            ? [title + page]
            : [.. pages.Select((content, index) => $"{title} ({index + 1}/{pages.Count}){content}")];
    }
}
