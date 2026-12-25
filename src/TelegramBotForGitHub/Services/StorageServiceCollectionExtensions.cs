using Azure.Data.Tables;
using Azure.Storage.Blobs;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TelegramBotForGitHub.Models.Configuration;
using TelegramBotForGitHub.Services.Interfaces;

namespace TelegramBotForGitHub.Services;

public static class StorageServiceCollectionExtensions
{
    private const string KeyContainerName = "data-protection";
    private const string KeyBlobName = "keys.xml";

    public static IServiceCollection AddBotStorage(this IServiceCollection services)
    {
        services.AddSingleton(provider =>
        {
            var options = provider.GetRequiredService<IOptions<TableStorageConfiguration>>().Value;
            return new TableClient(options.ConnectionString, options.TableName);
        });
        services.AddSingleton(provider => new BlobContainerClient(
            provider.GetRequiredService<IOptions<TableStorageConfiguration>>().Value.ConnectionString,
            KeyContainerName));

        // Must stay before AddDataProtection: that one reads the keys at startup and needs the container.
        services.AddHostedService<StorageInitializer>();

        // The keys live in the same storage account as the tokens. That protects a leaked table, not a leaked account.
        // For a deployment to Azure add ProtectKeysWithAzureKeyVault.
        services.AddDataProtection()
            .SetApplicationName("TelegramBotForGitHub")
            .PersistKeysToAzureBlobStorage(provider =>
                provider.GetRequiredService<BlobContainerClient>().GetBlobClient(KeyBlobName));

        services.AddScoped<IDbService, TableStorageService>();

        return services;
    }
}
