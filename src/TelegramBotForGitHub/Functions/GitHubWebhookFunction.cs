using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Net;
using System.Text;
using System.Security.Cryptography;
using Newtonsoft.Json;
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

            await ProcessGitHubEvent(eventType, Encoding.UTF8.GetString(payload), cancellationToken);

            var response = req.CreateResponse(HttpStatusCode.OK);
            response.Headers.Add("Content-Type", "application/json");
            await response.WriteStringAsync("{\"status\":\"ok\"}", cancellationToken);
            
            return response;
        }
        catch (Exception ex)
        {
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

    private async Task ProcessGitHubEvent(string eventType, string body, CancellationToken cancellationToken)
    {
        try
        {
            var repositoryUrl = ExtractRepositoryUrl(body);
            if (string.IsNullOrEmpty(repositoryUrl))
            {
                _logger.LogWarning("Could not extract repository URL from webhook");
                return;
            }

            var subscriptions = await _dbService.GetSubscriptionsAsync(repositoryUrl, cancellationToken);
            if (!subscriptions.Any())
            {
                _logger.LogInformation("No subscriptions found for repository {RepositoryUrl}", repositoryUrl);
                return;
            }

            object? eventData = eventType switch
            {
                "push" => JsonConvert.DeserializeObject<GitHubPushEvent>(body),
                "pull_request" => JsonConvert.DeserializeObject<GitHubPullRequestEvent>(body),
                "issues" => JsonConvert.DeserializeObject<GitHubIssueEvent>(body),
                _ => null
            };

            if (eventData == null)
            {
                _logger.LogWarning("Unsupported event type: {EventType}", eventType);
                return;
            }

            var message = await _telegramService.FormatGitHubNotificationAsync(eventType, eventData);

            foreach (var subscription in subscriptions)
            {
                if (subscription.Events.Contains(eventType))
                {
                    try
                    {
                        await _telegramService.SendNotificationAsync(subscription.ChatId, message, cancellationToken);
                        
                        await _dbService.LogNotificationEntityAsync(
                            new NotificationLogEntity() 
                            {
                                ChatId = subscription.ChatId,
                                RepositoryUrl = repositoryUrl,
                                EventType = eventType,
                                Message = message,
                                Success = true
                            }, cancellationToken);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogError(ex, "Error sending notification to chat {ChatId}", subscription.ChatId);
                        
                        await _dbService.LogNotificationEntityAsync(
                            new NotificationLogEntity() 
                            {
                                ChatId = subscription.ChatId,
                                RepositoryUrl = repositoryUrl,
                                EventType = eventType,
                                Message = message,
                                Success = false
                            }, cancellationToken);
                    }
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error processing GitHub event {EventType}", eventType);
        }
    }

    private string? ExtractRepositoryUrl(string body)
    {
        try
        {
            var json = JsonConvert.DeserializeObject<dynamic>(body);
            return json?.repository?.html_url?.ToString();
        }
        catch
        {
            return null;
        }
    }
}