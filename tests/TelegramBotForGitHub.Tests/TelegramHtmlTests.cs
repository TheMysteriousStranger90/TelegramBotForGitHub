using System.Xml.Linq;
using TelegramBotForGitHub.Commands.Core;

namespace TelegramBotForGitHub.Tests;

public sealed class TelegramHtmlTests
{
    [Fact]
    public void Link_WithSpecialCharacters_EscapesTextAndAddress() =>
        Assert.Equal(
            "<a href=\"https://x.test/?a=1&amp;b=&quot;2&quot;\">a &lt;b&gt; &amp; _*`</a>",
            TelegramHtml.Link("a <b> & _*`", "https://x.test/?a=1&b=\"2\""));

    [Theory]
    [InlineData("short", 10, "short")]
    [InlineData("0123456789", 10, "0123456789")]
    [InlineData("0123456789a", 10, "012345678…")]
    [InlineData("12345678🚀🚀", 10, "12345678…")]
    [InlineData("line one\r\nline two", 50, "line one line two")]
    [InlineData(null, 10, "")]
    public void Truncate_CutsWithoutBreakingCharacters(string? text, int maxLength, string expected) =>
        Assert.Equal(expected, TelegramHtml.Truncate(text, maxLength));

    [Fact]
    public void Paginate_WithFewItems_ReturnsOneMessageWithoutNumbers()
    {
        // Act
        var messages = TelegramHtml.Paginate("<b>Title</b>", ["one", "two"], "footer");

        // Assert
        Assert.Equal("<b>Title</b>\n\none\n\ntwo\n\nfooter", Assert.Single(messages));
    }

    [Fact]
    public void Paginate_WithManyItems_KeepsItemsWholeAndMessagesWithinTheLimit()
    {
        // Arrange
        var items = Enumerable.Range(1, 50)
            .Select(i => $"<b>#{i}#</b> {new string('&', 60).Replace("&", "&amp;")}")
            .ToList();

        // Act
        var messages = TelegramHtml.Paginate("<b>Title</b>", items, "<i>footer</i>");

        // Assert
        Assert.True(messages.Count > 1);
        Assert.All(messages, message => Assert.InRange(message.Length, 1, 4096));
        Assert.All(messages, message => XDocument.Parse($"<r>{message}</r>"));
        Assert.All(items, item => Assert.Single(messages, message => message.Contains(item)));
        Assert.StartsWith($"<b>Title</b> (1/{messages.Count})", messages[0]);
        Assert.EndsWith("<i>footer</i>", messages[^1]);
    }
}
