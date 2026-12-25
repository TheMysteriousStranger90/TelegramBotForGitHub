using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Net;
using System.Text;
using System.Security.Cryptography;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using TelegramBotForGitHub.Models;
using TelegramBotForGitHub.Services;
using Microsoft.Extensions.Options;
using TelegramBotForGitHub.Models.Configuration;
using TelegramBotForGitHub.Services.Interfaces;

namespace TelegramBotForGitHub.Functions;

public class GitHubWebhookFunction
{
    private const string SignaturePrefix = "sha256=";

    private readonly ILogger<GitHubWebhookFunction> _logger;
    private readonly IHostApplicationLifetime _lifetime;
    private readonly IDbService _dbService;
    private readonly ITelegramService _telegramService;
    private readonly GitHubConfiguration _gitHub;

    public GitHubWebhookFunction(
        ILogger<GitHubWebhookFunction> logger,
        IDbService cosmosDbService,
        ITelegramService telegramService,
        IOptions<GitHubConfiguration> gitHubOptions,
        IHostApplicationLifetime lifetime)
    {
        _logger = logger;
        _lifetime = lifetime;
        _dbService = cosmosDbService;
        _telegramService = telegramService;
        _gitHub = gitHubOptions.Value;
    }

    [Function("GitHubWebhook")]
    public async Task<HttpResponseData> Run(
        [HttpTrigger(AuthorizationLevel.Anonymous, "post", Route = "webhook/github")] HttpRequestData req)
    {
        // Not the invocation token: that one is cancelled when the caller disconnects,
        // and work that has started must finish anyway.
        var cancellationToken = _lifetime.ApplicationStopping;

        _logger.LogInformation("GitHub webhook received");

        try
        {
            // GitHub signs the exact bytes, so check them before decoding.
            using var buffer = new MemoryStream();
            await req.Body.CopyToAsync(buffer, cancellationToken);
            var payload = buffer.ToArray();

            if (!HasValidSignature(payload, GetHeader(req, "X-Hub-Signature-256")))
            {
                _logger.LogWarning("Invalid webhook signature");
                return req.CreateResponse(HttpStatusCode.Unauthorized);
            }

            var eventType = GetHeader(req, "X-GitHub-Event");
            if (string.IsNullOrEmpty(eventType))
            {
                _logger.LogWarning("Missing X-GitHub-Event header");
                return req.CreateResponse(HttpStatusCode.BadRequest);
            }

            await ProcessGitHubEventAsync(eventType, Encoding.UTF8.GetString(payload), cancellationToken);

            var response = req.CreateResponse(HttpStatusCode.OK);
            response.Headers.Add("Content-Type", "application/json");
            await response.WriteStringAsync("{\"status\":\"ok\"}", cancellationToken);
            
            return response;
        }
        catch (JsonException ex)
        {
            _logger.LogWarning(ex, "The GitHub webhook payload is not valid JSON");
            var response = req.CreateResponse(HttpStatusCode.BadRequest);
            await response.WriteStringAsync(
                "Invalid payload. Set the content type of the webhook to application/json.", cancellationToken);
            return response;
        }
        catch (Exception ex)
        {
            // GitHub marks the delivery as failed, so it can be sent again from the settings.
            _logger.LogError(ex, "Error processing GitHub webhook");
            return req.CreateResponse(HttpStatusCode.InternalServerError);
        }
    }

    private static string? GetHeader(HttpRequestData req, string name) =>
        req.Headers.TryGetValues(name, out var values) ? values.FirstOrDefault() : null;

    private bool HasValidSignature(byte[] payload, string? signature)
    {
        if (signature is null || !signature.StartsWith(SignaturePrefix, StringComparison.Ordinal))
        {
            return false;
        }

        var expected = Convert.ToHexStringLower(
            HMACSHA256.HashData(Encoding.UTF8.GetBytes(_gitHub.WebhookSecret), payload));

        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(signature[SignaturePrefix.Length..]),
            Encoding.ASCII.GetBytes(expected));
    }

    private async Task ProcessGitHubEventAsync(string eventType, string body, CancellationToken cancellationToken)
    {
        // A ping to a GitHub App has no repository.
        var repositoryUrl = JObject.Parse(body).SelectToken("repository.html_url")?.Value<string>();
        if (string.IsNullOrEmpty(repositoryUrl) || !GitHubEvents.Supported.Contains(eventType))
        {
            _logger.LogInformation("Ignoring GitHub event {EventType}", eventType);
            return;
        }

        var chats = (await _dbService.GetSubscriptionsAsync(repositoryUrl, cancellationToken))
            .Where(subscription => subscription.Events.Contains(eventType))
            .Select(subscription => subscription.ChatId)
            .ToList();
        if (chats.Count == 0)
        {
            _logger.LogInformation(
                "No subscriptions for {EventType} in repository {RepositoryUrl}", eventType, repositoryUrl);
            return;
        }

        var message = GitHubNotificationFormatter.Format(eventType, body);
        if (message is null)
        {
            _logger.LogInformation("This action of GitHub event {EventType} needs no notification", eventType);
            return;
        }

        foreach (var chatId in chats)
        {
            await NotifyAsync(chatId, repositoryUrl, eventType, message, cancellationToken);
        }
    }

    /// <summary>Never throws: a problem with one chat must not affect the others.</summary>
    private async Task NotifyAsync(
        long chatId, string repositoryUrl, string eventType, string message, CancellationToken cancellationToken)
    {
        var isDelivered = true;
        try
        {
            await _telegramService.SendNotificationAsync(chatId, message, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error sending notification to chat {ChatId}", chatId);
            isDelivered = false;
        }

        try
        {
            await _dbService.LogNotificationEntityAsync(
                new NotificationLogEntity
                {
                    ChatId = chatId,
                    RepositoryUrl = repositoryUrl,
                    EventType = eventType,
                    Message = message,
                    Success = isDelivered
                },
                cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error logging the notification for chat {ChatId}", chatId);
        }
    }
}
