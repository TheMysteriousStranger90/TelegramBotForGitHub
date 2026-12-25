using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging.Abstractions;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using TelegramBotForGitHub.Commands.Core;
using TelegramBotForGitHub.Commands.GitHubCommands;
using TelegramBotForGitHub.Models;
using TelegramBotForGitHub.Services;
using TelegramBotForGitHub.Tests.TestSupport;

namespace TelegramBotForGitHub.Tests;

public sealed class CommandRoutingTests
{
    private readonly TelegramBotRecorder _bot = new();

    [Theory]
    [InlineData("/help")]
    [InlineData("/HELP")]
    [InlineData("/help now")]
    [InlineData("/help\nnow")]
    [InlineData("/help@github_test_bot")]
    [InlineData("/help@GitHub_Test_Bot now")]
    public async Task Execute_WithKnownCommand_RunsIt(string text)
    {
        // Act
        await CreateHandler().Execute(CreateMessage(text), TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("GitHub Bot Commands", Assert.Single(_bot.Sent).Text);
    }

    [Theory]
    [InlineData("/notifications")]
    [InlineData("/helpme")]
    [InlineData("/a<b>&`_*")]
    public async Task Execute_WithUnknownCommandInPrivateChat_Replies(string text)
    {
        // Act
        await CreateHandler().Execute(CreateMessage(text), TestContext.Current.CancellationToken);

        // Assert
        var reply = Assert.Single(_bot.Sent);
        Assert.Contains("Unknown command", reply.Text);
        Assert.Equal(ParseMode.Html, reply.ParseMode);
        Assert.DoesNotContain("<b>&", reply.Text);
    }

    [Theory]
    [InlineData("/help@another_bot")]
    [InlineData("/unknown@another_bot")]
    [InlineData("/unknown")]
    [InlineData("just a message")]
    public async Task Execute_InGroupWithTextForSomeoneElse_StaysSilent(string text)
    {
        // Act
        await CreateHandler().Execute(CreateMessage(text, ChatType.Supergroup), TestContext.Current.CancellationToken);

        // Assert
        Assert.Empty(_bot.Sent);
    }

    [Theory]
    [InlineData("/help", "GitHub Bot Commands")]
    [InlineData("/unknown@github_test_bot", "Unknown command")]
    public async Task Execute_InGroupWithTextForThisBot_Replies(string text, string expected)
    {
        // Act
        await CreateHandler().Execute(CreateMessage(text, ChatType.Supergroup), TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains(expected, Assert.Single(_bot.Sent).Text);
    }

    [Fact]
    public async Task Help_NamesEveryEventOfSubscribe()
    {
        // Act
        await CreateHandler().Execute(CreateMessage("/help"), TestContext.Current.CancellationToken);

        // Assert
        var text = Assert.Single(_bot.Sent).Text;
        Assert.All(GitHubEvents.Supported, name => Assert.Contains($"<code>{name}</code>", text));
    }

    [Fact]
    public async Task Execute_WithSeveralMentions_AsksTelegramForTheNameOnce()
    {
        // Arrange
        var handler = CreateHandler();

        // Act
        await handler.Execute(CreateMessage("/help@github_test_bot"), TestContext.Current.CancellationToken);
        await handler.Execute(CreateMessage("/help@github_test_bot"), TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(1, _bot.GetMeCalls);
    }

    [Fact]
    public async Task Execute_WithEveryCommandNamedInHelp_FindsAnImplementation()
    {
        // Arrange
        await CreateHandler().Execute(CreateMessage("/help"), TestContext.Current.CancellationToken);
        await CreateHandler().Execute(CreateMessage("/start"), TestContext.Current.CancellationToken);
        await CreateHandler().Execute(CreateMessage("/unknown"), TestContext.Current.CancellationToken);
        var commands = typeof(TextBasedCommand).Assembly.GetTypes()
            .Where(type => type.IsSubclassOf(typeof(TextBasedCommand)) && !type.IsAbstract)
            .Select(type => (ICommand)RuntimeHelpers.GetUninitializedObject(type))
            .ToList();

        // Act
        var named = _bot.Sent
            .SelectMany(message => Regex.Matches(message.Text, @"(?<![\w/<])/[a-z]+"))
            .Select(match => match.Value)
            .Distinct()
            .Where(name => name != "/unknown");
        var missing = named.Where(name => !commands.Any(command => command.CanExecute(CreateMessage(name))));

        // Assert
        Assert.Empty(missing);
    }

    private CommandHandler CreateHandler() =>
        new(
            [
                new HelpCommand(_bot.Client),
                new StartCommand(_bot.Client),
                new UnhandledCommand(_bot.Client, NullLogger<UnhandledCommand>.Instance)
            ],
            new BotIdentity(_bot.Client),
            NullLogger<CommandHandler>.Instance);

    private static Message CreateMessage(string text, ChatType chatType = ChatType.Private) =>
        new()
        {
            Text = text,
            Chat = new Chat { Id = 5, Type = chatType },
            From = new User { Id = 5, FirstName = "Bohdan" }
        };
}
