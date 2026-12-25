using Telegram.Bot.Types;

namespace TelegramBotForGitHub.Commands.Core
{
    public abstract class TextBasedCommand : ICommand
    {
        protected abstract string Pattern { get; }

        public bool CanExecute(Message message) =>
            CommandText.Parse(message.Text) is { } command &&
            command.Name.Equals(Pattern, StringComparison.OrdinalIgnoreCase);

        public abstract Task Execute(Message message, CancellationToken cancellationToken);
    }
}
