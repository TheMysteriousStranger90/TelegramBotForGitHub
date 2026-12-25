# Telegram Bot for GitHub

This is a **Telegram bot** built with **.NET 10 Azure Functions (Isolated Worker model)** that integrates with **GitHub** to provide real-time notifications, OAuth-based login, and repository interaction. It is designed for local development with **ngrok** and **Azurite** (via Docker).

![Image 1](Screenshots/Screen1.png)
![Image 1](Screenshots/Screen2.png)
![Image 1](Screenshots/Screen3.png)
![Image 1](Screenshots/Screen4.png)
![Image 1](Screenshots/Screen5.png)

## Features

- GitHub OAuth authentication via `/auth` and `/logout`
- Profile commands like `/profile`, `/myrepos`, `/myissues`, `/mypullrequests`
- Check issues and pull requests for other users.
- Subscribe/unsubscribe to specific repositories
- Notification support for specific repositories:
   - Push events
   - Pull requests
   - Issues
- Supports GitHub webhooks and Telegram webhooks
- Azure Table Storage used for storing subscriptions

## Technologies

- **Backend**: .NET 10, C#
- **Framework**: Azure Functions v4 (.NET Isolated Worker)
- **Database**: Azure Table Storage
- **API Clients**:
  - `Telegram.Bot` for Telegram Bot API
  - `HttpClient` for GitHub REST API
- **Tooling**:
  - **Azurite**: Local Azure Storage emulator.
  - **Ngrok**: Exposes local endpoints to the internet for webhook testing.

---

## Getting Started (Local Development)

Follow these steps to set up and run the project on your local machine.

### Prerequisites

- [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- [Azure Functions Core Tools v4](https://learn.microsoft.com/azure/azure-functions/functions-run-local)
- [Docker Desktop](https://www.docker.com/products/docker-desktop/)
- [Ngrok Account & CLI](https://ngrok.com/download)
- A **Telegram Bot**. Create one by talking to [@BotFather](https://t.me/BotFather) and get your API token.
- A **GitHub OAuth App**. Create one in your GitHub settings:
  - Go to `Settings` > `Developer settings` > `OAuth Apps` > `New OAuth App`.
  - **Homepage URL**: Use your ngrok URL (e.g., `https://your-subdomain.ngrok-free.app`).
  - **Authorization callback URL**: Set it to `https://your-subdomain.ngrok-free.app/api/auth/github/callback`.

### Run Azurite Storage Emulator:
   Open a terminal and run the following Docker command to start a local Azurite instance.
```bash
docker pull mcr.microsoft.com/azure-storage/azurite
docker run -p 10000:10000 -p 10001:10001 -p 10002:10002 -v c:/azurite:/data mcr.microsoft.com/azure-storage/azurite
```

### Expose your local host with Ngrok:
   The Azure Functions project runs on port 7071 by default. Open a new terminal and run:
```bash
ngrok http 7071
```
Ngrok will give you a public Forwarding URL (e.g., https://<random-string>.ngrok-free.app). Copy this URL.

### Configure your settings:
   Create a file named `local.settings.json` in `src/TelegramBotForGitHub`. Paste the content below and fill in your own credentials.

```json
{
  "IsEncrypted": false,
  "Values": {
    "AzureWebJobsStorage": "UseDevelopmentStorage=true",
    "FUNCTIONS_WORKER_RUNTIME": "dotnet-isolated",
    "Telegram__Token": "<your-telegram-bot-token>",
    "Telegram__WebhookSecret": "<random string, 32-256 characters: A-Z, a-z, 0-9, _ and ->",
    "GitHub__Token": "<your-github-token>",
    "GitHub__WebhookSecret": "<your-webhook-secret>",
    "GitHub__ClientId": "<your-github-client-id>",
    "GitHub__ClientSecret": "<your-github-client-secret>",
    "GitHub__AppId": "<your-github-app-id>",
    "GitHub__PrivateKey": "<your-github-app-private-key>",
    "GitHub__RedirectUri": "https://<your-ngrok-subdomain>.ngrok-free.app/api/auth/github/callback",
    "TableStorage__ConnectionString": "DefaultEndpointsProtocol=http;AccountName=devstoreaccount1;AccountKey=Eby8vdM02xNOcqFlqUwJPLlmEtlCDXJ1OUzFT50uSRZ6IFsuFq2UVErCz4I6tq/K1SZFPTOtr/KBHBeksoGMGw==;BlobEndpoint=http://127.0.0.1:10000/devstoreaccount1;QueueEndpoint=http://127.0.0.1:10001/devstoreaccount1;TableEndpoint=http://127.0.0.1:10002/devstoreaccount1;",
    "TableStorage__TableName": "TelegramBotData",
    "BaseUrl": "https://<your-ngrok-subdomain>.ngrok-free.app"
  },
  "Host": {
    "LocalHttpPort": 7071,
    "CORS": "*"
  }
}
```

`Telegram__WebhookSecret` proves that updates come from Telegram. Generate a random value in PowerShell:

```powershell
$b = New-Object byte[] 32; [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($b); -join ($b | ForEach-Object { $_.ToString('x2') })
```

After changing it, run `bot.ps1` or call `POST /api/setup/webhook` again so that Telegram learns the new value.

### Run the Application:
You can run the project from your IDE (Visual Studio, Rider, VS Code) or using the PowerShell script `src/TelegramBotForGitHub/bot.ps1`.

### Run the tests:
```bash
dotnet test
```
Docker must be running: the storage tests start a temporary Azurite container.

## Contributing
Pull requests are welcome. For major changes, please open an issue first to discuss what you would like to change.

## Author

Bohdan Harabadzhyu (Bohdan Garabagiu)

## License

[MIT](https://choosealicense.com/licenses/mit/)

## YouTube Review
<details>
<summary>Watch Video Review</summary>

[![YouTube](https://img.youtube.com/vi/x5k0No31Q4A/maxresdefault.jpg)](https://youtu.be/x5k0No31Q4A)
</details>