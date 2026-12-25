using Moq;
using Telegram.Bot;
using Telegram.Bot.Requests;
using Telegram.Bot.Requests.Abstractions;
using Telegram.Bot.Types;

namespace TelegramBotForGitHub.Tests.TestSupport;

/// <summary>Stands in for the Telegram API and keeps the messages the bot sends.</summary>
internal sealed class TelegramBotRecorder
{
    public const string Username = "github_test_bot";

    private readonly Mock<ITelegramBotClient> _client = new();

    public TelegramBotRecorder()
    {
        _client.Setup(c => c.SendRequest(It.IsAny<IRequest<Message>>(), It.IsAny<CancellationToken>()))
            .Callback((IRequest<Message> request, CancellationToken cancellationToken) =>
            {
                Tokens.Add(cancellationToken);
                if (request is SendMessageRequest { ChatId.Identifier: { } chatId } && chatId == FailingChatId)
                {
                    throw new InvalidOperationException("The user blocked the bot");
                }

                switch (request)
                {
                    case SendMessageRequest message:
                        Sent.Add(message);
                        break;
                    case EditMessageTextRequest message:
                        Edited.Add(message);
                        break;
                }
            })
            .ReturnsAsync(new Message());
        _client.Setup(c => c.SendRequest(It.IsAny<IRequest<BotFullInfo>>(), It.IsAny<CancellationToken>()))
            .Callback(() => GetMeCalls++)
            .ReturnsAsync(new BotFullInfo { Id = 1, IsBot = true, FirstName = "Bot", Username = Username });
    }

    public ITelegramBotClient Client => _client.Object;

    public List<SendMessageRequest> Sent { get; } = [];

    public List<EditMessageTextRequest> Edited { get; } = [];

    public List<CancellationToken> Tokens { get; } = [];

    /// <summary>Messages to this chat fail.</summary>
    public long? FailingChatId { get; set; }

    public int GetMeCalls { get; private set; }
}
