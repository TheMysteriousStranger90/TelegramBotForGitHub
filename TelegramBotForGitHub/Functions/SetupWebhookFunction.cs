using Microsoft.Azure.Functions.Worker;
using Microsoft.Azure.Functions.Worker.Http;
using Microsoft.Extensions.Options;
using TelegramBotForGitHub.Models.Configuration;
using Microsoft.Extensions.Logging;
using System.Net;
using Telegram.Bot;

namespace TelegramBotForGitHub.Functions;

public class SetupWebhookFunction
{
    private readonly ILogger<SetupWebhookFunction> _logger;
    private readonly ITelegramBotClient _telegramBotClient;
    private readonly BotConfiguration _bot;
    private readonly TelegramConfiguration _telegram;

    public SetupWebhookFunction(
        ILogger<SetupWebhookFunction> logger,
        ITelegramBotClient telegramBotClient,
        IOptions<BotConfiguration> botOptions,
        IOptions<TelegramConfiguration> telegramOptions)
    {
        _logger = logger;
        _telegramBotClient = telegramBotClient;
        _bot = botOptions.Value;
        _telegram = telegramOptions.Value;
    }

    [Function("SetupWebhook")]
    public async Task<HttpResponseData> Run(
        [HttpTrigger(AuthorizationLevel.Function, "post", Route = "setup/webhook")] HttpRequestData req,
        CancellationToken cancellationToken)
    {
        _logger.LogInformation("Setting up Telegram webhook");

        try
        {
            var webhookUrl = $"{_bot.BaseUrl}/api/webhook/telegram";
            
            await _telegramBotClient.SetWebhook(
                webhookUrl,
                secretToken: _telegram.WebhookSecret,
                cancellationToken: cancellationToken);
            
            _logger.LogInformation("Telegram webhook set to {WebhookUrl}", webhookUrl);

            var response = req.CreateResponse(HttpStatusCode.OK);
            response.Headers.Add("Content-Type", "application/json");
            
            var result = new
            {
                status = "success",
                webhook_url = webhookUrl,
                message = "Telegram webhook has been set successfully"
            };
            
            await response.WriteStringAsync(System.Text.Json.JsonSerializer.Serialize(result), cancellationToken);
            return response;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error setting up Telegram webhook");
            
            var response = req.CreateResponse(HttpStatusCode.InternalServerError);
            response.Headers.Add("Content-Type", "application/json");
            
            var result = new
            {
                status = "error",
                message = "Failed to set the Telegram webhook. See the logs for details."
            };
            
            await response.WriteStringAsync(System.Text.Json.JsonSerializer.Serialize(result), cancellationToken);
            return response;
        }
    }
}