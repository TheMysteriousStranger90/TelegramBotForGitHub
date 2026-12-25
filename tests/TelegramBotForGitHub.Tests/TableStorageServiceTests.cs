using Azure.Data.Tables;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using TelegramBotForGitHub.Models;
using TelegramBotForGitHub.Services.Interfaces;
using TelegramBotForGitHub.Tests.TestSupport;

namespace TelegramBotForGitHub.Tests;

public sealed class TableStorageServiceTests(AzuriteFixture azurite) : IAsyncLifetime
{
    private const string AccessToken = "ghu_plain-access-token";
    private const string RefreshToken = "ghr_plain-refresh-token";

    private readonly string _tableName = "T" + Guid.NewGuid().ToString("N");
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero));
    private ServiceProvider _provider = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private IDbService Db => _provider.GetRequiredService<IDbService>();

    public async ValueTask InitializeAsync() => _provider = await azurite.StartStorageAsync(_tableName, _time);

    public ValueTask DisposeAsync() => _provider.DisposeAsync();

    [Fact]
    public async Task CreateOrUpdateTokenAsync_KeepsOnlyEncryptedTokensInTheTable()
    {
        // Act
        await Db.CreateOrUpdateTokenAsync(CreateToken(5), Token);

        // Assert
        var row = (await azurite.GetTable(_tableName).GetEntityAsync<TableEntity>("GitHubOAuthToken", "5", cancellationToken: Token)).Value;
        Assert.All(row.Keys, key => Assert.DoesNotContain("_plain-", row[key]?.ToString() ?? string.Empty));
        var stored = await Db.GetGitHubTokenAsync(5, Token);
        Assert.Equal(AccessToken, stored?.AccessToken);
        Assert.Equal(RefreshToken, stored?.RefreshToken);
        Assert.Equal(_time.GetUtcNow().UtcDateTime.AddHours(8), stored?.ExpiresAt);
    }

    [Fact]
    public async Task GetGitHubTokenAsync_AfterRestart_StillDecrypts()
    {
        // Arrange
        await Db.CreateOrUpdateTokenAsync(CreateToken(5), Token);
        await using var restarted = await azurite.StartStorageAsync(_tableName, _time);

        // Act
        var token = await restarted.GetRequiredService<IDbService>().GetGitHubTokenAsync(5, Token);

        // Assert
        Assert.Equal(AccessToken, token?.AccessToken);
    }

    [Fact]
    public async Task GetGitHubTokenAsync_WithPlainTextRow_ReturnsNull()
    {
        // Arrange: a row written before encryption was added
        await azurite.GetTable(_tableName).AddEntityAsync(
            new TableEntity("GitHubOAuthToken", "5") { ["UserId"] = 5L, ["AccessToken"] = AccessToken, ["IsActive"] = true },
            Token);

        // Act
        var token = await Db.GetGitHubTokenAsync(5, Token);

        // Assert
        Assert.Null(token);
    }

    [Fact]
    public async Task GetGitHubTokenAsync_WithTokenCopiedFromAnotherUser_ReturnsNull()
    {
        // Arrange
        await Db.CreateOrUpdateTokenAsync(CreateToken(5), Token);
        var table = azurite.GetTable(_tableName);
        var row = (await table.GetEntityAsync<TableEntity>("GitHubOAuthToken", "5", cancellationToken: Token)).Value;
        row.RowKey = "6";
        row["UserId"] = 6L;
        await table.AddEntityAsync(row, Token);

        // Act
        var token = await Db.GetGitHubTokenAsync(6, Token);

        // Assert
        Assert.Null(token);
    }

    [Fact]
    public async Task ReplaceTokenAsync_WhenTheRowChangedMeanwhile_KeepsTheNewerToken()
    {
        // Arrange
        await Db.CreateOrUpdateTokenAsync(CreateToken(5), Token);
        var stale = await Db.GetGitHubTokenAsync(5, Token);
        await Db.CreateOrUpdateTokenAsync(CreateToken(5, "ghu_newer"), Token);

        // Act
        stale!.AccessToken = "ghu_stale";
        var replaced = await Db.ReplaceTokenAsync(stale, Token);

        // Assert
        Assert.False(replaced);
        Assert.Equal("ghu_newer", (await Db.GetGitHubTokenAsync(5, Token))?.AccessToken);
    }

    [Fact]
    public async Task ReplaceTokenAsync_Twice_Succeeds()
    {
        // Arrange
        await Db.CreateOrUpdateTokenAsync(CreateToken(5), Token);
        var token = await Db.GetGitHubTokenAsync(5, Token);

        // Act and assert
        Assert.True(await Db.ReplaceTokenAsync(token!, Token));
        Assert.True(await Db.ReplaceTokenAsync(token!, Token));
    }

    [Fact]
    public async Task DeleteTokenAsync_RemovesTheRowOnce()
    {
        // Arrange
        await Db.CreateOrUpdateTokenAsync(CreateToken(5), Token);

        // Act and assert
        Assert.True(await Db.DeleteTokenAsync(5, version: null, Token));
        Assert.False(await Db.DeleteTokenAsync(5, version: null, Token));
        Assert.Null(await Db.GetGitHubTokenAsync(5, Token));
    }

    [Fact]
    public async Task DeleteTokenAsync_WithOldVersion_KeepsTheNewerToken()
    {
        // Arrange
        await Db.CreateOrUpdateTokenAsync(CreateToken(5), Token);
        var old = await Db.GetGitHubTokenAsync(5, Token);
        await Db.CreateOrUpdateTokenAsync(CreateToken(5, "ghu_newer"), Token);

        // Act
        var deleted = await Db.DeleteTokenAsync(5, old!.Version, Token);

        // Assert
        Assert.False(deleted);
        Assert.Equal("ghu_newer", (await Db.GetGitHubTokenAsync(5, Token))?.AccessToken);
    }

    [Fact]
    public async Task TakeAuthStateAsync_WithParallelCallbacks_GivesTheStateToOnlyOne()
    {
        // Arrange
        var state = CreateState(5);
        await Db.CreateAuthStateAsync(state, Token);

        // Act
        var taken = await Task.WhenAll(Enumerable.Range(0, 10).Select(_ => Db.TakeAuthStateAsync(state.State, Token)));

        // Assert
        Assert.Equal(5, Assert.Single(taken, result => result is not null)!.UserId);
        Assert.Null(await Db.TakeAuthStateAsync(state.State, Token));
    }

    [Theory]
    [InlineData("")]
    [InlineData("a/b\\c#d?e")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public async Task TakeAuthStateAsync_WithUnknownState_ReturnsNull(string state) =>
        Assert.Null(await Db.TakeAuthStateAsync(state, Token));

    [Fact]
    public async Task CreateAuthStateAsync_RemovesTheUsersEarlierLinksOnly()
    {
        // Arrange
        var earlier = CreateState(5);
        var someoneElse = CreateState(6);
        var latest = CreateState(5);
        await Db.CreateAuthStateAsync(earlier, Token);
        await Db.CreateAuthStateAsync(someoneElse, Token);

        // Act
        await Db.CreateAuthStateAsync(latest, Token);

        // Assert
        Assert.Null(await Db.TakeAuthStateAsync(earlier.State, Token));
        Assert.NotNull(await Db.TakeAuthStateAsync(someoneElse.State, Token));
        Assert.NotNull(await Db.TakeAuthStateAsync(latest.State, Token));
    }

    [Fact]
    public async Task CreateSubscriptionAsync_InGroup_RemembersWhoSubscribed()
    {
        // Arrange
        const string url = "https://github.com/octocat/hello";

        // Act
        await Db.CreateSubscriptionAsync(
            new ChatSubscription { ChatId = -100, UserId = 5, RepositoryUrl = url, Events = ["push"] }, Token);

        // Assert
        var stored = Assert.Single(await Db.GetChatSubscriptionsAsync(-100, Token));
        Assert.Equal(5, stored.UserId);
        Assert.Equal("-100_aHR0cHM6Ly9naXRodWIuY29tL29jdG9jYXQvaGVsbG8=", stored.Id);
    }

    private GitHubOAuthToken CreateToken(long userId, string accessToken = AccessToken) =>
        new()
        {
            UserId = userId,
            AccessToken = accessToken,
            RefreshToken = RefreshToken,
            CreatedAt = _time.GetUtcNow().UtcDateTime,
            ExpiresAt = _time.GetUtcNow().UtcDateTime.AddHours(8)
        };

    private GitHubAuthState CreateState(long userId) =>
        new()
        {
            UserId = userId,
            State = Guid.NewGuid().ToString(),
            CreatedAt = _time.GetUtcNow().UtcDateTime,
            ExpiresAt = _time.GetUtcNow().UtcDateTime.AddMinutes(10)
        };
}
