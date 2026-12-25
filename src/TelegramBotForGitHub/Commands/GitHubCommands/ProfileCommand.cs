using Telegram.Bot;
using Telegram.Bot.Types;
using Telegram.Bot.Types.Enums;
using TelegramBotForGitHub.Commands.Core;
using TelegramBotForGitHub.Models;
using TelegramBotForGitHub.Services;
using TelegramBotForGitHub.Services.Interfaces;

namespace TelegramBotForGitHub.Commands.GitHubCommands;

public sealed class ProfileCommand(
    ITelegramBotClient telegramClient,
    IGitHubAuthService authService,
    GitHubApiClient gitHub) : TextBasedCommand
{
    protected override string Pattern => "profile";

    public override async Task Execute(Message message, CancellationToken cancellationToken)
    {
        await telegramClient.SendMessage(
            message.Chat.Id,
            await GetTextAsync(message, cancellationToken),
            parseMode: ParseMode.Html,
            cancellationToken: cancellationToken);
    }

    private async Task<string> GetTextAsync(Message message, CancellationToken cancellationToken)
    {
        var token = message.From is { } user
            ? await authService.GetUserTokenAsync(user.Id, cancellationToken)
            : null;
        if (token is null)
        {
            return MyGitHubCommand.NotConnectedText;
        }

        var result = await gitHub.GetProfileAsync(token.AccessToken, cancellationToken);
        return result.Value is { } profile ? Format(profile) : GitHubListing.Describe(result.Error);
    }

    private static string Format(GitHubUserProfile profile)
    {
        var bio = string.IsNullOrWhiteSpace(profile.Bio)
            ? string.Empty
            : $"<b>Bio:</b> {TelegramHtml.Escape(TelegramHtml.Truncate(profile.Bio, 500))}\n";

        return $"""
            👤 <b>GitHub Profile</b>

            <b>Name:</b> {TelegramHtml.Escape(profile.Name ?? profile.Login)}
            <b>Username:</b> {TelegramHtml.Code(profile.Login)}
            {bio}<b>Public Repos:</b> {profile.PublicRepos}
            <b>Followers:</b> {profile.Followers}
            <b>Following:</b> {profile.Following}

            🔗 {TelegramHtml.Link("View on GitHub", profile.HtmlUrl)}
            """;
    }
}
