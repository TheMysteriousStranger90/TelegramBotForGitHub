using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace TelegramBotForGitHub.Tests.TestSupport;

/// <summary>Keeps every rendered log line, so a test can assert what never reaches the log.</summary>
internal sealed class RecordingLogger<T> : ILogger<T>
{
    private readonly ConcurrentQueue<string> _entries = new();

    public string Output => string.Join(Environment.NewLine, _entries);

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(
        LogLevel logLevel,
        EventId eventId,
        TState state,
        Exception? exception,
        Func<TState, Exception?, string> formatter) =>
        _entries.Enqueue($"{logLevel}: {formatter(state, exception)} {exception}");
}
