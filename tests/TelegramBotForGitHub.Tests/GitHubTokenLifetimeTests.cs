using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using TelegramBotForGitHub.Models;
using TelegramBotForGitHub.Services;
using TelegramBotForGitHub.Services.Interfaces;
using TelegramBotForGitHub.Tests.TestSupport;

namespace TelegramBotForGitHub.Tests;

public sealed class GitHubTokenLifetimeTests(AzuriteFixture azurite) : IAsyncLifetime
{
    private const long UserId = 5;
    private const string BadRefreshToken = """{"error":"bad_refresh_token"}""";

    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero));
    private readonly RecordingLogger<GitHubAuthService> _logger = new();
    private readonly GitHubStub _gitHub = new();
    private ServiceProvider _provider = null!;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private IDbService Db => _provider.GetRequiredService<IDbService>();

    public async ValueTask InitializeAsync() =>
        _provider = await azurite.StartStorageAsync("T" + Guid.NewGuid().ToString("N"), _time);

    public ValueTask DisposeAsync() => _provider.DisposeAsync();

    [Fact]
    public async Task ExchangeCodeForTokenAsync_StoresTheRefreshTokenAndExpiry()
    {
        // Arrange
        var service = CreateService();
        var url = await service.GetAuthorizationUrl(UserId, Token);
        var state = url[(url.IndexOf("state=", StringComparison.Ordinal) + "state=".Length)..];

        // Act
        await service.ExchangeCodeForTokenAsync("code", state, Token);
        var repeated = await service.ExchangeCodeForTokenAsync("code", state, Token);

        // Assert
        var stored = await Db.GetGitHubTokenAsync(UserId, Token);
        Assert.Equal("ghu_1", stored?.AccessToken);
        Assert.Equal("ghr_1", stored?.RefreshToken);
        Assert.Equal(_time.GetUtcNow().UtcDateTime.AddHours(8), stored?.ExpiresAt);
        Assert.Null(repeated);
        Assert.Single(_gitHub.TokenRequests);
    }

    [Fact]
    public async Task GetUserTokenAsync_WithFreshToken_DoesNotCallGitHub()
    {
        // Arrange
        await StoreTokenAsync(expiresIn: TimeSpan.FromHours(8));

        // Act
        var token = await CreateService().GetUserTokenAsync(UserId, Token);

        // Assert
        Assert.Equal("ghu_old", token?.AccessToken);
        Assert.Empty(_gitHub.Requests);
    }

    [Fact]
    public async Task GetUserTokenAsync_WithTokenThatNeverExpires_DoesNotCallGitHub()
    {
        // Arrange
        await StoreTokenAsync(expiresIn: null);
        _time.Advance(TimeSpan.FromDays(365));

        // Act
        var token = await CreateService().GetUserTokenAsync(UserId, Token);

        // Assert
        Assert.Equal("ghu_old", token?.AccessToken);
        Assert.Empty(_gitHub.Requests);
    }

    [Fact]
    public async Task GetUserTokenAsync_WithExpiredToken_RefreshesAndStoresIt()
    {
        // Arrange
        await StoreTokenAsync(expiresIn: TimeSpan.FromHours(8));
        _time.Advance(TimeSpan.FromHours(9));

        // Act
        var token = await CreateService().GetUserTokenAsync(UserId, Token);

        // Assert
        var request = Assert.Single(_gitHub.TokenRequests);
        Assert.Contains("\"grant_type\":\"refresh_token\"", request);
        Assert.Contains("ghr_old", request);
        Assert.Equal("ghu_1", token?.AccessToken);
        var stored = await Db.GetGitHubTokenAsync(UserId, Token);
        Assert.Equal(("ghu_1", "ghr_1"), (stored?.AccessToken, stored?.RefreshToken));
        Assert.DoesNotContain("ghu_", _logger.Output);
        Assert.DoesNotContain("ghr_", _logger.Output);
    }

    [Fact]
    public async Task GetUserTokenAsync_WithParallelCommands_RefreshesOnce()
    {
        // Arrange
        await StoreTokenAsync(expiresIn: TimeSpan.FromMinutes(1));

        // Act
        var tokens = await Task.WhenAll(
            Enumerable.Range(0, 8).Select(_ => CreateService().GetUserTokenAsync(UserId, Token)));

        // Assert
        Assert.All(tokens, token => Assert.Equal("ghu_1", token?.AccessToken));
        Assert.Single(_gitHub.TokenRequests);
    }

    [Fact]
    public async Task GetUserTokenAsync_WhenGitHubRejectsTheRefreshToken_EndsTheSession()
    {
        // Arrange
        await StoreTokenAsync(expiresIn: TimeSpan.FromMinutes(-1));
        _gitHub.TokenResponse = _ => BadRefreshToken;

        // Act
        var isAuthorized = await CreateService().IsUserAuthorizedAsync(UserId, Token);

        // Assert
        Assert.False(isAuthorized);
        Assert.Null(await Db.GetGitHubTokenAsync(UserId, Token));
    }

    [Fact]
    public async Task GetUserTokenAsync_WhenTheRefreshTokenHasExpired_EndsTheSessionWithoutCallingGitHub()
    {
        // Arrange
        await StoreTokenAsync(expiresIn: TimeSpan.FromHours(8));
        _time.Advance(TimeSpan.FromDays(200));

        // Act
        var token = await CreateService().GetUserTokenAsync(UserId, Token);

        // Assert
        Assert.Null(token);
        Assert.Empty(_gitHub.Requests);
        Assert.Null(await Db.GetGitHubTokenAsync(UserId, Token));
    }

    [Fact]
    public async Task GetUserTokenAsync_WhenGitHubIsDown_KeepsTheSessionForLater()
    {
        // Arrange
        await StoreTokenAsync(expiresIn: TimeSpan.FromMinutes(-1));
        _gitHub.TokenStatus = HttpStatusCode.BadGateway;

        // Act
        var whileDown = await CreateService().GetUserTokenAsync(UserId, Token);
        _gitHub.TokenStatus = HttpStatusCode.OK;
        var afterwards = await CreateService().GetUserTokenAsync(UserId, Token);

        // Assert
        Assert.Null(whileDown);
        Assert.Equal("ghu_1", afterwards?.AccessToken);
    }

    [Fact]
    public async Task GetUserTokenAsync_WhenGitHubIsDownButTheTokenStillWorks_ReturnsIt()
    {
        // Arrange
        await StoreTokenAsync(expiresIn: TimeSpan.FromMinutes(2));
        _gitHub.TokenStatus = HttpStatusCode.BadGateway;

        // Act
        var token = await CreateService().GetUserTokenAsync(UserId, Token);

        // Assert
        Assert.Equal("ghu_old", token?.AccessToken);
    }

    [Fact]
    public async Task GetUserTokenAsync_WhenAnotherInstanceRefreshedFirst_UsesItsToken()
    {
        // Arrange
        await StoreTokenAsync(expiresIn: TimeSpan.FromMinutes(-1));
        _gitHub.BeforeTokenResponse = () => StoreTokenAsync(TimeSpan.FromHours(8), "ghu_other");
        _gitHub.TokenResponse = _ => BadRefreshToken;

        // Act
        var token = await CreateService().GetUserTokenAsync(UserId, Token);

        // Assert
        Assert.Equal("ghu_other", token?.AccessToken);
    }

    [Fact]
    public async Task GetUserTokenAsync_WhenTheUserLoggedOutMeanwhile_RevokesTheNewToken()
    {
        // Arrange
        await StoreTokenAsync(expiresIn: TimeSpan.FromMinutes(-1));
        _gitHub.BeforeTokenResponse = () => Db.DeleteTokenAsync(UserId, version: null, Token);

        // Act
        var token = await CreateService().GetUserTokenAsync(UserId, Token);

        // Assert
        Assert.Null(token);
        Assert.Null(await Db.GetGitHubTokenAsync(UserId, Token));
        Assert.Contains("ghu_1", Assert.Single(_gitHub.RevokeRequests).Body);
    }

    [Fact]
    public async Task LogoutUserAsync_RevokesTheTokenAndForgetsIt()
    {
        // Arrange
        await StoreTokenAsync(expiresIn: TimeSpan.FromHours(8));

        // Act
        var result = await CreateService().LogoutUserAsync(UserId, Token);

        // Assert
        Assert.Equal(LogoutResult.Revoked, result);
        Assert.Null(await Db.GetGitHubTokenAsync(UserId, Token));
        var revoke = Assert.Single(_gitHub.RevokeRequests);
        Assert.Contains("ghu_old", revoke.Body);
        Assert.Equal(
            "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes("test-client-id:test-client-secret")),
            revoke.Authorization);
    }

    [Fact]
    public async Task LogoutUserAsync_WithExpiredToken_RevokesTheRefreshedOne()
    {
        // Arrange
        await StoreTokenAsync(expiresIn: TimeSpan.FromMinutes(-1));

        // Act
        var result = await CreateService().LogoutUserAsync(UserId, Token);

        // Assert
        Assert.Equal(LogoutResult.Revoked, result);
        Assert.Contains("ghu_1", Assert.Single(_gitHub.RevokeRequests).Body);
    }

    [Fact]
    public async Task LogoutUserAsync_WhenGitHubFails_StillForgetsTheTokenAndSaysSo()
    {
        // Arrange
        await StoreTokenAsync(expiresIn: TimeSpan.FromHours(8));
        _gitHub.RevokeStatus = HttpStatusCode.InternalServerError;

        // Act
        var result = await CreateService().LogoutUserAsync(UserId, Token);

        // Assert
        Assert.Equal(LogoutResult.NotConfirmed, result);
        Assert.Null(await Db.GetGitHubTokenAsync(UserId, Token));
    }

    [Fact]
    public async Task LogoutUserAsync_WhenGitHubTimesOut_StillForgetsTheToken()
    {
        // Arrange
        await StoreTokenAsync(expiresIn: TimeSpan.FromHours(8));
        _gitHub.RevokeFailure = new TaskCanceledException("timeout");

        // Act
        var result = await CreateService().LogoutUserAsync(UserId, Token);

        // Assert
        Assert.Equal(LogoutResult.NotConfirmed, result);
        Assert.Null(await Db.GetGitHubTokenAsync(UserId, Token));
    }

    [Fact]
    public async Task LogoutUserAsync_WhenNotConnected_CallsNothing()
    {
        // Act
        var result = await CreateService().LogoutUserAsync(UserId, Token);

        // Assert
        Assert.Equal(LogoutResult.NotConnected, result);
        Assert.Empty(_gitHub.Requests);
    }

    private GitHubAuthService CreateService() =>
        new(Db, TestOptions.GitHub, TestOptions.Bot, _time, new HttpClient(_gitHub, disposeHandler: false), _logger);

    private Task StoreTokenAsync(TimeSpan? expiresIn, string accessToken = "ghu_old")
    {
        var now = _time.GetUtcNow().UtcDateTime;
        return Db.CreateOrUpdateTokenAsync(
            new GitHubOAuthToken
            {
                UserId = UserId,
                AccessToken = accessToken,
                RefreshToken = expiresIn is null ? null : "ghr_old",
                CreatedAt = now,
                ExpiresAt = expiresIn is null ? null : now + expiresIn,
                RefreshTokenExpiresAt = expiresIn is null ? null : now.AddDays(180)
            },
            Token);
    }

    /// <summary>GitHub's token endpoints: issues ghu_1, ghu_2, ... and accepts revocations.</summary>
    private sealed class GitHubStub : HttpMessageHandler
    {
        private int _issued;

        public List<(string Method, string Body, string? Authorization)> Requests { get; } = [];

        public IEnumerable<string> TokenRequests => Requests.Where(r => r.Method == "POST").Select(r => r.Body);

        public IEnumerable<(string Method, string Body, string? Authorization)> RevokeRequests =>
            Requests.Where(r => r.Method == "DELETE");

        public HttpStatusCode TokenStatus { get; set; } = HttpStatusCode.OK;

        public HttpStatusCode RevokeStatus { get; set; } = HttpStatusCode.NoContent;

        public Exception? RevokeFailure { get; set; }

        public Func<Task> BeforeTokenResponse { get; set; } = () => Task.CompletedTask;

        public Func<int, string> TokenResponse { get; set; } = number => JsonSerializer.Serialize(new
        {
            access_token = $"ghu_{number}",
            expires_in = 28800,
            refresh_token = $"ghr_{number}",
            refresh_token_expires_in = 15897600,
            scope = "",
            token_type = "bearer"
        });

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var body = await request.Content!.ReadAsStringAsync(cancellationToken);
            lock (Requests)
            {
                Requests.Add((request.Method.Method, body, request.Headers.Authorization?.ToString()));
            }

            if (request.Method == HttpMethod.Delete)
            {
                Assert.Equal("https://api.github.com/applications/test-client-id/token", request.RequestUri!.ToString());
                return RevokeFailure is null ? new HttpResponseMessage(RevokeStatus) : throw RevokeFailure;
            }

            Assert.Equal("https://github.com/login/oauth/access_token", request.RequestUri!.ToString());
            await BeforeTokenResponse();
            return TokenStatus == HttpStatusCode.OK
                ? new HttpResponseMessage(TokenStatus) { Content = new StringContent(TokenResponse(Interlocked.Increment(ref _issued))) }
                : new HttpResponseMessage(TokenStatus);
        }
    }
}
