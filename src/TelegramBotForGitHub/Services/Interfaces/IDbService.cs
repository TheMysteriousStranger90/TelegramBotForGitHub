using TelegramBotForGitHub.Models;

namespace TelegramBotForGitHub.Services.Interfaces
{
    public interface IDbService
    {
        // GitHub OAuth Methods
        Task<GitHubOAuthToken?> GetGitHubTokenAsync(long userId, CancellationToken cancellationToken);
        Task CreateOrUpdateTokenAsync(GitHubOAuthToken token, CancellationToken cancellationToken);

        /// <summary>Overwrites the token it was read from. Returns false when the row has changed or gone since then.</summary>
        Task<bool> ReplaceTokenAsync(GitHubOAuthToken token, CancellationToken cancellationToken);

        /// <summary>Returns false when there is no row, or its version is not the given one. Null means any version.</summary>
        Task<bool> DeleteTokenAsync(long userId, string? version, CancellationToken cancellationToken);

        // GitHub Auth State Methods
        Task CreateAuthStateAsync(GitHubAuthState authState, CancellationToken cancellationToken);

        /// <summary>Returns the state and deletes it, so that only one caller ever gets it.</summary>
        Task<GitHubAuthState?> TakeAuthStateAsync(string state, CancellationToken cancellationToken);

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