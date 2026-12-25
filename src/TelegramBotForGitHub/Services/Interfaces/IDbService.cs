using TelegramBotForGitHub.Models;

namespace TelegramBotForGitHub.Services.Interfaces
{
    public interface IDbService
    {
        // GitHub OAuth Methods
        Task<GitHubOAuthToken?> GetGitHubTokenAsync(long userId, CancellationToken cancellationToken);
        Task CreateOrUpdateTokenAsync(GitHubOAuthToken token, CancellationToken cancellationToken);
        Task DeactivateUserTokenAsync(long userId, CancellationToken cancellationToken);

        // GitHub Auth State Methods
        Task CreateAuthStateAsync(GitHubAuthState authState, CancellationToken cancellationToken);
        Task<GitHubAuthState?> GetAuthStateAsync(string state, CancellationToken cancellationToken);
        Task UpdateAuthStateAsync(GitHubAuthState authState, CancellationToken cancellationToken);

        // Chat Subscription Methods
        Task<List<ChatSubscription>> GetSubscriptionsAsync(string repositoryUrl, CancellationToken cancellationToken);
        Task<ChatSubscription?> GetSubscriptionAsync(long chatId, string repositoryUrl, CancellationToken cancellationToken);
        Task CreateSubscriptionAsync(ChatSubscription subscription, CancellationToken cancellationToken);
        Task UpdateSubscriptionAsync(ChatSubscription subscription, CancellationToken cancellationToken);
        Task<List<ChatSubscription>> GetChatSubscriptionsAsync(long chatId, CancellationToken cancellationToken);
        Task<List<ChatSubscription>> GetSubscriptionsForRepositoryAsync(string repositoryUrl, CancellationToken cancellationToken);

        // Notification Log Methods
        Task LogNotificationEntityAsync(NotificationLogEntity entity, CancellationToken cancellationToken);
        Task<List<NotificationLogEntity>> GetNotificationLogsAsync(long chatId, CancellationToken cancellationToken);
    }
}