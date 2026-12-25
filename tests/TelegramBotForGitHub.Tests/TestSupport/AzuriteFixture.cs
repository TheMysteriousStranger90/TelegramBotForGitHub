using Azure.Data.Tables;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Testcontainers.Azurite;
using TelegramBotForGitHub.Models.Configuration;
using TelegramBotForGitHub.Services;
using TelegramBotForGitHub.Tests.TestSupport;

[assembly: AssemblyFixture(typeof(AzuriteFixture))]

namespace TelegramBotForGitHub.Tests.TestSupport;

/// <summary>One throwaway Azurite container for the whole test run.</summary>
public sealed class AzuriteFixture : IAsyncLifetime
{
    private readonly AzuriteContainer _container =
        new AzuriteBuilder("mcr.microsoft.com/azure-storage/azurite:3.38.0").WithInMemoryPersistence().Build();

    public async ValueTask InitializeAsync() => await _container.StartAsync();

    public ValueTask DisposeAsync() => _container.DisposeAsync();

    public TableClient GetTable(string tableName) => new(_container.GetConnectionString(), tableName);

    /// <summary>Storage registered the way the app registers it. A second call with the same table acts as a restart.</summary>
    public async Task<ServiceProvider> StartStorageAsync(string tableName, TimeProvider timeProvider)
    {
        var provider = new ServiceCollection()
            .AddSingleton(typeof(ILogger<>), typeof(NullLogger<>))
            .AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance)
            .AddSingleton(timeProvider)
            .AddSingleton(Options.Create(new TableStorageConfiguration
            {
                ConnectionString = _container.GetConnectionString(),
                TableName = tableName
            }))
            .AddBotStorage()
            .BuildServiceProvider();
        foreach (var service in provider.GetServices<IHostedService>())
        {
            await service.StartAsync(TestContext.Current.CancellationToken);
        }

        return provider;
    }
}
