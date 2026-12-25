using Microsoft.Extensions.Options;
using TelegramBotForGitHub.Models.Configuration;

namespace TelegramBotForGitHub.Tests.TestSupport;

internal static class TestOptions
{
    public static IOptions<BotConfiguration> Bot { get; } =
        Options.Create(new BotConfiguration { BaseUrl = "https://bot.example" });

    public static IOptions<GitHubConfiguration> GitHub { get; } =
        Options.Create(new GitHubConfiguration
        {
            ClientId = "test-client-id",
            ClientSecret = "test-client-secret",
            WebhookSecret = "test-webhook-secret"
        });

    public static IOptions<TelegramConfiguration> Telegram { get; } =
        Options.Create(new TelegramConfiguration
        {
            Token = "1:test-token",
            WebhookSecret = "test-telegram-secret-0123456789abcdef"
        });
}
