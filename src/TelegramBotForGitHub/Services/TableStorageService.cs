using System.Security.Cryptography;
using Azure;
using Azure.Data.Tables;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using TelegramBotForGitHub.Models;
using TelegramBotForGitHub.Services.Interfaces;

namespace TelegramBotForGitHub.Services
{
    public class TableStorageService : IDbService
    {
        private readonly TableClient _tableClient;
        private readonly IDataProtectionProvider _dataProtection;
        private readonly TimeProvider _timeProvider;
        private readonly ILogger<TableStorageService> _logger;

        public TableStorageService(
            TableClient tableClient,
            IDataProtectionProvider dataProtection,
            TimeProvider timeProvider,
            ILogger<TableStorageService> logger)
        {
            _tableClient = tableClient;
            _dataProtection = dataProtection;
            _timeProvider = timeProvider;
            _logger = logger;
        }
        
        #region GitHub OAuth Methods

        public async Task<GitHubOAuthToken?> GetGitHubTokenAsync(long userId, CancellationToken cancellationToken)
        {
            var response = await _tableClient.GetEntityIfExistsAsync<GitHubOAuthTokenEntity>(
                GitHubOAuthTokenEntity.Partition, userId.ToString(), cancellationToken: cancellationToken);
            if (!response.HasValue)
            {
                return null;
            }

            try
            {
                return response.Value!.ToGitHubOAuthToken(CreateProtector(userId).Unprotect);
            }
            catch (CryptographicException ex)
            {
                // Written before encryption was added, or the encryption keys are lost or unavailable.
                _logger.LogWarning(ex, "The stored GitHub token of user {UserId} cannot be decrypted", userId);
                return null;
            }
        }

        public async Task CreateOrUpdateTokenAsync(GitHubOAuthToken token, CancellationToken cancellationToken)
        {
            await _tableClient.UpsertEntityAsync(
                ToEntity(token), TableUpdateMode.Replace, cancellationToken);
            _logger.LogInformation("GitHub token saved for user {UserId}", token.UserId);
        }

        public async Task<bool> ReplaceTokenAsync(GitHubOAuthToken token, CancellationToken cancellationToken)
        {
            var version = token.Version ?? throw new ArgumentException("The token was not read from storage.", nameof(token));

            try
            {
                var response = await _tableClient.UpdateEntityAsync(
                    ToEntity(token), new ETag(version), TableUpdateMode.Replace, cancellationToken);
                token.Version = response.Headers.ETag?.ToString();
                return true;
            }
            catch (RequestFailedException ex) when (ex.Status is 404 or 412)
            {
                return false;
            }
        }

        public async Task<bool> DeleteTokenAsync(long userId, string? version, CancellationToken cancellationToken) =>
            await TryDeleteAsync(
                GitHubOAuthTokenEntity.Partition,
                userId.ToString(),
                version is null ? ETag.All : new ETag(version),
                cancellationToken);

        private GitHubOAuthTokenEntity ToEntity(GitHubOAuthToken token) =>
            GitHubOAuthTokenEntity.FromGitHubOAuthToken(token, CreateProtector(token.UserId).Protect);

        // The user ID is part of the key, so a row copied to another user does not decrypt.
        private IDataProtector CreateProtector(long userId) =>
            _dataProtection.CreateProtector("GitHubOAuthToken.v1", userId.ToString());

        #endregion

        #region GitHub Auth State Methods

        public async Task CreateAuthStateAsync(GitHubAuthState authState, CancellationToken cancellationToken)
        {
            // Only the latest link works. This also clears links that nobody opened.
            var earlier = _tableClient.QueryAsync<GitHubAuthStateEntity>(
                entity => entity.PartitionKey == GitHubAuthStateEntity.Partition && entity.UserId == authState.UserId,
                cancellationToken: cancellationToken);
            await foreach (var entity in earlier)
            {
                await TryDeleteAsync(entity.PartitionKey, entity.RowKey, ETag.All, cancellationToken);
            }

            await _tableClient.AddEntityAsync(GitHubAuthStateEntity.FromGitHubAuthState(authState), cancellationToken);
            _logger.LogInformation("Auth state created for user {UserId}", authState.UserId);
        }

        public async Task<GitHubAuthState?> TakeAuthStateAsync(string state, CancellationToken cancellationToken)
        {
            // The value comes from the URL and becomes a row key, so accept only what the bot issues.
            if (!Guid.TryParseExact(state, "D", out _))
            {
                return null;
            }

            var response = await _tableClient.GetEntityIfExistsAsync<GitHubAuthStateEntity>(
                GitHubAuthStateEntity.Partition, state, cancellationToken: cancellationToken);

            return response.HasValue &&
                   await TryDeleteAsync(GitHubAuthStateEntity.Partition, state, response.Value!.ETag, cancellationToken)
                ? response.Value.ToGitHubAuthState()
                : null;
        }

        private async Task<bool> TryDeleteAsync(
            string partitionKey, string rowKey, ETag etag, CancellationToken cancellationToken)
        {
            try
            {
                // Azure.Data.Tables does not throw for a missing row, it returns the 404 response.
                var response = await _tableClient.DeleteEntityAsync(partitionKey, rowKey, etag, cancellationToken);
                return !response.IsError;
            }
            catch (RequestFailedException ex) when (ex.Status is 404 or 412)
            {
                return false;
            }
        }

        #endregion

        #region ChatSubscription Methods
        
        public async Task<List<ChatSubscription>> GetSubscriptionsAsync(string repositoryUrl, CancellationToken cancellationToken)
        {
            return await GetSubscriptionsForRepositoryAsync(repositoryUrl, cancellationToken);
        }

        public async Task<ChatSubscription?> GetSubscriptionAsync(long chatId, string repositoryUrl, CancellationToken cancellationToken)
        {
            try
            {
                var rowKey = $"{chatId}_{Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(repositoryUrl))}";
                var response = await _tableClient.GetEntityAsync<ChatSubscriptionEntity>("ChatSubscription", rowKey, cancellationToken: cancellationToken);
                return response.Value.ToChatSubscription();
            }
            catch (RequestFailedException ex) when (ex.Status == 404)
            {
                return null;
            }
            catch (RequestFailedException ex) when (ex.Status == 503)
            {
                _logger.LogWarning(ex, "Table Storage service unavailable when getting subscription for chat {ChatId}",
                    chatId);
                throw new InvalidOperationException(
                    "Database service is temporarily unavailable. Please try again later.", ex);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting subscription for chat {ChatId} and repository {RepositoryUrl}",
                    chatId, repositoryUrl);
                throw;
            }
        }

        public async Task CreateSubscriptionAsync(ChatSubscription subscription, CancellationToken cancellationToken)
        {
            try
            {
                subscription.Id = Guid.NewGuid().ToString();
                subscription.CreatedAt = _timeProvider.GetUtcNow().UtcDateTime;
                subscription.UpdatedAt = _timeProvider.GetUtcNow().UtcDateTime;
                subscription.IsActive = true;

                var entity = ChatSubscriptionEntity.FromChatSubscription(subscription);
                await _tableClient.AddEntityAsync(entity, cancellationToken: cancellationToken);
                _logger.LogInformation("Subscription created for chat {ChatId} and repository {RepositoryUrl}",
                    subscription.ChatId, subscription.RepositoryUrl);
            }
            catch (RequestFailedException ex) when (ex.Status == 503)
            {
                _logger.LogWarning(ex, "Table Storage service unavailable when creating subscription for chat {ChatId}",
                    subscription.ChatId);
                throw new InvalidOperationException(
                    "Database service is temporarily unavailable. Please try again later.", ex);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating subscription for chat {ChatId} and repository {RepositoryUrl}",
                    subscription.ChatId, subscription.RepositoryUrl);
                throw;
            }
        }

        public async Task UpdateSubscriptionAsync(ChatSubscription subscription, CancellationToken cancellationToken)
        {
            try
            {
                subscription.UpdatedAt = _timeProvider.GetUtcNow().UtcDateTime;
                var entity = ChatSubscriptionEntity.FromChatSubscription(subscription);
                await _tableClient.UpsertEntityAsync(entity, cancellationToken: cancellationToken);
                _logger.LogInformation("Subscription updated for chat {ChatId} and repository {RepositoryUrl}",
                    subscription.ChatId, subscription.RepositoryUrl);
            }
            catch (RequestFailedException ex) when (ex.Status == 503)
            {
                _logger.LogWarning(ex, "Table Storage service unavailable when updating subscription for chat {ChatId}",
                    subscription.ChatId);
                throw new InvalidOperationException(
                    "Database service is temporarily unavailable. Please try again later.", ex);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating subscription for chat {ChatId} and repository {RepositoryUrl}",
                    subscription.ChatId, subscription.RepositoryUrl);
                throw;
            }
        }

        public async Task<List<ChatSubscription>> GetChatSubscriptionsAsync(long chatId, CancellationToken cancellationToken)
        {
            try
            {
                var query = _tableClient.QueryAsync<ChatSubscriptionEntity>(
                    entity => entity.PartitionKey == "ChatSubscription" && entity.ChatId == chatId, cancellationToken: cancellationToken);

                var subscriptions = new List<ChatSubscription>();
                await foreach (var entity in query)
                {
                    subscriptions.Add(entity.ToChatSubscription());
                }

                return subscriptions;
            }
            catch (RequestFailedException ex) when (ex.Status == 503)
            {
                _logger.LogWarning(ex, "Table Storage service unavailable when getting subscriptions for chat {ChatId}",
                    chatId);
                throw new InvalidOperationException(
                    "Database service is temporarily unavailable. Please try again later.", ex);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting subscriptions for chat {ChatId}", chatId);
                throw;
            }
        }

        public async Task<List<ChatSubscription>> GetSubscriptionsForRepositoryAsync(string repositoryUrl, CancellationToken cancellationToken)
        {
            try
            {
                var query = _tableClient.QueryAsync<ChatSubscriptionEntity>(
                    entity => entity.PartitionKey == "ChatSubscription" && 
                              entity.RepositoryUrl == repositoryUrl && 
                              entity.IsActive == true, cancellationToken: cancellationToken);

                var subscriptions = new List<ChatSubscription>();
                await foreach (var entity in query)
                {
                    subscriptions.Add(entity.ToChatSubscription());
                }

                return subscriptions;
            }
            catch (RequestFailedException ex) when (ex.Status == 503)
            {
                _logger.LogWarning(ex,
                    "Table Storage service unavailable when getting subscriptions for repository {RepositoryUrl}",
                    repositoryUrl);
                throw new InvalidOperationException(
                    "Database service is temporarily unavailable. Please try again later.", ex);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error getting subscriptions for repository {RepositoryUrl}", repositoryUrl);
                throw;
            }
        }

        #endregion
        
        #region Notification Log Methods

        public async Task LogNotificationEntityAsync(NotificationLogEntity entity, CancellationToken cancellationToken)
        {
            try
            {
                entity.RowKey = Guid.NewGuid().ToString();
                entity.CreatedAt = _timeProvider.GetUtcNow().UtcDateTime;

                await _tableClient.AddEntityAsync(entity, cancellationToken: cancellationToken);
                _logger.LogInformation("Notification log entity created for chat {ChatId}", entity.ChatId);
            }
            catch (RequestFailedException ex) when (ex.Status == 503)
            {
                _logger.LogWarning(ex, "Table Storage service unavailable when logging notification for chat {ChatId}", entity.ChatId);
                throw new InvalidOperationException("Database service is temporarily unavailable. Please try again later.", ex);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error logging notification for chat {ChatId}", entity.ChatId);
                throw;
            }
        }
        
        public async Task<List<NotificationLogEntity>> GetNotificationLogsAsync(long chatId, CancellationToken cancellationToken)
        {
            try
            {
                var query = _tableClient.QueryAsync<NotificationLogEntity>(
                    entity => entity.PartitionKey == "NotificationLog" && entity.ChatId == chatId, cancellationToken: cancellationToken);

                var logs = new List<NotificationLogEntity>();
                await foreach (var entity in query)
                {
                    logs.Add(entity);
                }

                return logs
                    .OrderByDescending(e => e.CreatedAt)
                    .Take(10)
                    .ToList();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error retrieving notification logs for chat {ChatId}", chatId);
                throw;
            }
        }
        
        #endregion
    }
}