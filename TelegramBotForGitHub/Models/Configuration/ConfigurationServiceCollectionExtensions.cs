using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace TelegramBotForGitHub.Models.Configuration;

public static class ConfigurationServiceCollectionExtensions
{
    /// <summary>Binds the settings and makes the app fail at startup when a required one is missing.</summary>
    public static IServiceCollection AddBotConfiguration(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddValidatedOptions<BotConfiguration>(configuration)
            .PostConfigure(options => options.BaseUrl = options.BaseUrl.TrimEnd('/'));
        services.AddValidatedOptions<TelegramConfiguration>(configuration.GetSection(TelegramConfiguration.SectionName));
        services.AddValidatedOptions<GitHubConfiguration>(configuration.GetSection(GitHubConfiguration.SectionName));
        services.AddValidatedOptions<TableStorageConfiguration>(configuration.GetSection(TableStorageConfiguration.SectionName));

        return services;
    }

    private static OptionsBuilder<TOptions> AddValidatedOptions<TOptions>(
        this IServiceCollection services,
        IConfiguration section) where TOptions : class =>
        services.AddOptions<TOptions>()
            .Bind(section)
            .ValidateDataAnnotations()
            .ValidateOnStart();
}
