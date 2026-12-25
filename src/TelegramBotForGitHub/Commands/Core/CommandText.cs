namespace TelegramBotForGitHub.Commands.Core;

/// <summary>The "/name@bot" part at the start of a message.</summary>
internal sealed record CommandText(string Name, string? Mention)
{
    /// <summary>Returns null when the text is not a command.</summary>
    public static CommandText? Parse(string? text)
    {
        if (text is null || !text.StartsWith('/'))
        {
            return null;
        }

        var end = text.AsSpan().IndexOfAny(' ', '\n', '\t');
        var command = end < 0 ? text[1..] : text[1..end];

        return command.Split('@', 2) is [var name, var mention]
            ? new CommandText(name, mention)
            : new CommandText(command, null);
    }
}
