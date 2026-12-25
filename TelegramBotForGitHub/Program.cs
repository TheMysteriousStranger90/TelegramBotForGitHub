using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using Telegram.Bot;
using TelegramBotForGitHub.Commands.Core;
using TelegramBotForGitHub.Commands.GitHubCommands;
using TelegramBotForGitHub.Converters;
using TelegramBotForGitHub.Models.Configuration;
using TelegramBotForGitHub.Services;
using TelegramBotForGitHub.Services.Interfaces;

var builder = FunctionsApplication.CreateBuilder(args);

JsonConvert.DefaultSettings = () => new JsonSerializerSettings
{
    Converters =
    {
        new UnixDateTimeConverter(),
        new TelegramEnumConverter()
    },
    NullValueHandling = NullValueHandling.Ignore,
    MissingMemberHandling = MissingMemberHandling.Ignore,
    Error = (_, args) => args.ErrorContext.Handled = true
};

builder.Services.AddBotConfiguration(builder.Configuration);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddHttpClient();

builder.Services.AddSingleton<ITelegramBotClient>(provider =>
    new TelegramBotClient(provider.GetRequiredService<IOptions<TelegramConfiguration>>().Value.Token));
builder.Services.AddScoped<IDbService, TableStorageService>();
builder.Services.AddScoped<ITelegramService, TelegramService>();
builder.Services.AddScoped<IGitHubAuthService, GitHubAuthService>();
builder.Services.AddScoped<CommandHandler>();

// CommandHandler runs the first match, so the order matters and UnhandledCommand stays last.
builder.Services.AddScoped<ICommand, StartCommand>();
builder.Services.AddScoped<ICommand, AuthCommand>();
builder.Services.AddScoped<ICommand, ProfileCommand>();
builder.Services.AddScoped<ICommand, HelpCommand>();
builder.Services.AddScoped<ICommand, LogoutCommand>();
builder.Services.AddScoped<ICommand, MyReposCommand>();
builder.Services.AddScoped<ICommand, UserReposCommand>();
builder.Services.AddScoped<ICommand, MyIssuesCommand>();
builder.Services.AddScoped<ICommand, UserIssuesCommand>();
builder.Services.AddScoped<ICommand, MyPullRequestsCommand>();
builder.Services.AddScoped<ICommand, UserPullRequestsCommand>();
builder.Services.AddScoped<ICommand, SubReposCommand>();
builder.Services.AddScoped<ICommand, SubscribeCommand>();
builder.Services.AddScoped<ICommand, UnsubscribeCommand>();
builder.Services.AddScoped<ICommand, SubNotificationsCommand>();
builder.Services.AddScoped<ICommand, MyNotificationsCommand>();
builder.Services.AddScoped<ICommand, UserNotificationsCommand>();
builder.Services.AddScoped<ICommand, UnhandledCommand>();

await builder.Build().RunAsync();
