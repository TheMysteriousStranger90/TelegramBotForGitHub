using Azure.Data.Tables;
using Azure.Storage.Blobs;
using Microsoft.Extensions.Hosting;

namespace TelegramBotForGitHub.Services;

/// <summary>Creates the table and the container for the encryption keys once, at startup.</summary>
internal sealed class StorageInitializer(TableClient table, BlobContainerClient keyContainer) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await table.CreateIfNotExistsAsync(cancellationToken);
        await keyContainer.CreateIfNotExistsAsync(cancellationToken: cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
