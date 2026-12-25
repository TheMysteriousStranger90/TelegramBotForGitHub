using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TelegramBotForGitHub.Models.Configuration;

namespace TelegramBotForGitHub.Tests;

public sealed class ConfigurationTests
{
    [Fact]
    public void Validate_WithAllSettings_Passes()
    {
        // Arrange
        using var provider = CreateProvider(ValidSettings());

        // Act
        provider.GetRequiredService<IStartupValidator>().Validate();

        // Assert
        Assert.Equal("TelegramBotData", provider.GetRequiredService<IOptions<TableStorageConfiguration>>().Value.TableName);
    }

    [Theory]
    [InlineData("Telegram:Token", nameof(TelegramConfiguration.Token))]
    [InlineData("Telegram:WebhookSecret", nameof(TelegramConfiguration.WebhookSecret))]
    [InlineData("GitHub:ClientId", nameof(GitHubConfiguration.ClientId))]
    [InlineData("GitHub:ClientSecret", nameof(GitHubConfiguration.ClientSecret))]
    [InlineData("GitHub:WebhookSecret", nameof(GitHubConfiguration.WebhookSecret))]
    [InlineData("TableStorage:ConnectionString", nameof(TableStorageConfiguration.ConnectionString))]
    [InlineData("BaseUrl", nameof(BotConfiguration.BaseUrl))]
    public void Validate_WithoutRequiredSetting_NamesTheMissingSetting(string key, string property)
    {
        // Arrange
        var settings = ValidSettings();
        settings.Remove(key);
        using var provider = CreateProvider(settings);

        // Act
        var exception = Assert.Throws<OptionsValidationException>(
            () => provider.GetRequiredService<IStartupValidator>().Validate());

        // Assert
        Assert.Contains(property, exception.Message);
    }

    [Theory]
    [InlineData("too-short")]
    [InlineData("0123456789abcdef 0123456789abcdef")]
    public void Validate_WithSecretTelegramWouldReject_Fails(string secret)
    {
        // Arrange
        var settings = ValidSettings();
        settings["Telegram:WebhookSecret"] = secret;
        using var provider = CreateProvider(settings);

        // Act
        var exception = Assert.Throws<OptionsValidationException>(
            () => provider.GetRequiredService<IStartupValidator>().Validate());

        // Assert
        Assert.Contains("WebhookSecret must be", exception.Message);
        Assert.DoesNotContain(secret, exception.Message);
    }

    [Fact]
    public void BaseUrl_WithTrailingSlash_IsNormalized()
    {
        // Arrange
        var settings = ValidSettings();
        settings["BaseUrl"] = "https://bot.example/";
        using var provider = CreateProvider(settings);

        // Act
        var baseUrl = provider.GetRequiredService<IOptions<BotConfiguration>>().Value.BaseUrl;

        // Assert
        Assert.Equal("https://bot.example", baseUrl);
    }

    private static ServiceProvider CreateProvider(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        return new ServiceCollection().AddBotConfiguration(configuration).BuildServiceProvider();
    }

    private static Dictionary<string, string?> ValidSettings() => new()
    {
        ["Telegram:Token"] = "1:token",
        ["Telegram:WebhookSecret"] = "0123456789abcdef0123456789abcdef",
        ["GitHub:ClientId"] = "client-id",
        ["GitHub:ClientSecret"] = "client-secret",
        ["GitHub:WebhookSecret"] = "webhook-secret",
        ["TableStorage:ConnectionString"] = "UseDevelopmentStorage=true",
        ["BaseUrl"] = "https://bot.example"
    };
}
