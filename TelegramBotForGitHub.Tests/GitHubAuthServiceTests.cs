using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Time.Testing;
using Moq;
using TelegramBotForGitHub.Models;
using TelegramBotForGitHub.Services;
using TelegramBotForGitHub.Services.Interfaces;
using TelegramBotForGitHub.Tests.TestSupport;

namespace TelegramBotForGitHub.Tests;

public class GitHubAuthServiceTests
{
    private readonly Mock<IDbService> _dbServiceMock;
    private readonly FakeTimeProvider _timeProvider = new(new DateTimeOffset(2026, 1, 15, 12, 0, 0, TimeSpan.Zero));
    private readonly Mock<ILogger<GitHubAuthService>> _loggerMock;
    private readonly GitHubAuthService _service;

    public GitHubAuthServiceTests()
    {
        _dbServiceMock = new Mock<IDbService>();
        _loggerMock = new Mock<ILogger<GitHubAuthService>>();

        _service = new GitHubAuthService(
            _dbServiceMock.Object,
            TestOptions.GitHub,
            TestOptions.Bot,
            _timeProvider,
            new HttpClient(),
            _loggerMock.Object);
    }

    [Fact]
    public async Task IsUserAuthorizedAsync_WithValidToken_ReturnsTrue()
    {
        // Arrange
        var userId = 123L;
        var token = new GitHubOAuthToken
        {
            UserId = userId,
            IsActive = true,
            AccessToken = "token",
            Id = Guid.NewGuid().ToString(),
            CreatedAt = DateTime.UtcNow
        };

        _dbServiceMock.Setup(x => x.GetGitHubTokenAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(token);

        // Act
        var result = await _service.IsUserAuthorizedAsync(userId, TestContext.Current.CancellationToken);

        // Assert
        Assert.True(result);
    }

    [Fact]
    public async Task IsUserAuthorizedAsync_WithNoToken_ReturnsFalse()
    {
        // Arrange
        var userId = 123L;
        _dbServiceMock.Setup(x => x.GetGitHubTokenAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((GitHubOAuthToken?)null);

        // Act
        var result = await _service.IsUserAuthorizedAsync(userId, TestContext.Current.CancellationToken);

        // Assert
        Assert.False(result);
    }

    [Fact]
    public async Task GetAuthorizationUrl_ReturnsValidUrl()
    {
        // Arrange
        var userId = 123L;

        // Act
        var url = await _service.GetAuthorizationUrl(userId, TestContext.Current.CancellationToken);

        // Assert
        Assert.Contains("github.com/login/oauth/authorize", url);
        Assert.Contains("client_id=test-client-id", url);
        Assert.Contains("scope=", url);
    }

    [Fact]
    public async Task GetAuthorizationUrl_StoresStateThatExpiresInTenMinutes()
    {
        // Arrange
        GitHubAuthState? stored = null;
        _dbServiceMock.Setup(x => x.CreateAuthStateAsync(It.IsAny<GitHubAuthState>(), It.IsAny<CancellationToken>()))
            .Callback<GitHubAuthState, CancellationToken>((state, _) => stored = state);

        // Act
        await _service.GetAuthorizationUrl(123L, TestContext.Current.CancellationToken);

        // Assert
        Assert.Equal(_timeProvider.GetUtcNow().UtcDateTime.AddMinutes(10), stored?.ExpiresAt);
    }

    [Fact]
    public async Task ExchangeCodeForTokenAsync_WithExpiredState_ReturnsNull()
    {
        // Arrange
        var state = new GitHubAuthState
        {
            UserId = 123L,
            State = "state",
            ExpiresAt = _timeProvider.GetUtcNow().UtcDateTime.AddMinutes(10)
        };
        _dbServiceMock.Setup(x => x.GetAuthStateAsync("state", It.IsAny<CancellationToken>())).ReturnsAsync(state);
        _timeProvider.Advance(TimeSpan.FromMinutes(11));

        // Act
        var token = await _service.ExchangeCodeForTokenAsync("code", "state", TestContext.Current.CancellationToken);

        // Assert
        Assert.Null(token);
        Assert.False(state.IsUsed);
    }

    [Fact]
    public async Task LogoutUserAsync_CallsDeactivateToken()
    {
        // Arrange
        var userId = 123L;

        // Act
        await _service.LogoutUserAsync(userId, TestContext.Current.CancellationToken);

        // Assert
        _dbServiceMock.Verify(x => x.DeactivateUserTokenAsync(userId, It.IsAny<CancellationToken>()), Times.Once);
    }
}