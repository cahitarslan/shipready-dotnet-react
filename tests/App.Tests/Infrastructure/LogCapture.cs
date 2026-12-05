using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace App.Tests.Infrastructure;

public sealed record CapturedLog(string Category, LogLevel Level, string Message, string? State, string? Exception);

/// <summary>Records every log entry that passes the app's configured log filters.</summary>
public sealed class LogCapture : ILoggerProvider
{
    private readonly ConcurrentQueue<CapturedLog> entries = new();

    public IReadOnlyCollection<CapturedLog> Entries => [.. entries];

    public ILogger CreateLogger(string categoryName) => new CaptureLogger(this, categoryName);

    public void Dispose()
    {
    }

    private sealed class CaptureLogger(LogCapture owner, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            owner.entries.Enqueue(new CapturedLog(category, logLevel, formatter(state, exception), state?.ToString(), exception?.ToString()));
    }
}
