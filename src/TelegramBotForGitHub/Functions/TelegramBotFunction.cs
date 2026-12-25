using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Telegram.Bot;
using Telegram.Bot.Types;
using TelegramBotForGitHub.Models.Configuration;
using TelegramBotForGitHub.Services.Interfaces;

namespace TelegramBotForGitHub.Functions
{
    public class TelegramBotFunction
    {
        private const string SecretTokenHeader = "X-Telegram-Bot-Api-Secret-Token";

        private readonly ITelegramService _telegramService;
        private readonly ILogger<TelegramBotFunction> _logger;
        private readonly IHostApplicationLifetime _lifetime;
        private readonly TelegramConfiguration _telegram;

        public TelegramBotFunction(
            ITelegramService telegramService,
            ILogger<TelegramBotFunction> logger,
            IHostApplicationLifetime lifetime,
            IOptions<TelegramConfiguration> telegramOptions)
        {
            _telegramService = telegramService;
            _logger = logger;
            _lifetime = lifetime;
            _telegram = telegramOptions.Value;
        }

        [Function("TelegramBot")]
        public async Task<HttpResponseData> Run(
            [HttpTrigger(AuthorizationLevel.Anonymous, "get", "post", Route = "webhook/telegram")] HttpRequestData req)
        {
            // Not the invocation token: that one is cancelled when the caller disconnects,
            // and work that has started must finish anyway.
            var cancellationToken = _lifetime.ApplicationStopping;

            var response = req.CreateResponse(HttpStatusCode.OK);
            response.Headers.Add("Content-Type", "application/json; charset=utf-8");

            if (req.Method.Equals("GET", StringComparison.OrdinalIgnoreCase))
            {
                await response.WriteStringAsync("{ \"status\": \"ok\" }", cancellationToken);
                return response;
            }

            if (!HasValidSecretToken(req))
            {
                _logger.LogWarning("Rejected a Telegram update without a valid secret token");
                return req.CreateResponse(HttpStatusCode.Unauthorized);
            }

            try
            {
                var requestBody = await new StreamReader(req.Body).ReadToEndAsync(cancellationToken);

                if (string.IsNullOrWhiteSpace(requestBody))
                {
                    _logger.LogWarning("Received empty webhook body.");
                    await response.WriteStringAsync("{ \"status\": \"ok\", \"message\": \"Empty body acknowledged\" }", cancellationToken);
                    return response;
                }

                var update = JsonSerializer.Deserialize<Update>(requestBody, JsonBotAPI.Options);

                if (update == null)
                {
                    _logger.LogWarning("Failed to deserialize update or update is null");
                    await response.WriteStringAsync("{ \"status\": \"ok\", \"message\": \"Null update acknowledged\" }", cancellationToken);
                    return response;
                }

                if (update.Message != null)
                {
                    await _telegramService.HandleUpdateAsync(update.Message, cancellationToken);
                    _logger.LogInformation("Update {UpdateId} processed successfully.", update.Id);
                }
                else
                {
                    _logger.LogInformation("Received an update of type '{UpdateType}' which is not a message. Skipping.", update.Type);
                }

                await response.WriteStringAsync("{ \"status\": \"ok\", \"message\": \"Webhook processed\" }", cancellationToken);
                return response;
            }
            catch (JsonException jsonEx)
            {
                _logger.LogError(jsonEx, "CRITICAL: Failed to deserialize webhook body.");
                await response.WriteStringAsync("{ \"status\": \"ok\", \"message\": \"Invalid JSON format acknowledged\" }", cancellationToken);
                return response;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "CRITICAL: An unhandled error occurred while processing the webhook.");
                await response.WriteStringAsync("{ \"status\": \"ok\", \"message\": \"Critical error acknowledged\" }", cancellationToken);
                return response;
            }
        }

        private bool HasValidSecretToken(HttpRequestData req) =>
            req.Headers.TryGetValues(SecretTokenHeader, out var values) &&
            CryptographicOperations.FixedTimeEquals(
                Encoding.UTF8.GetBytes(values.First()),
                Encoding.UTF8.GetBytes(_telegram.WebhookSecret));
    }
}
