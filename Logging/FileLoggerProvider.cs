using Microsoft.Extensions.Logging;

namespace PlaneMCPServer.Logging;

/// <summary>Minimal file logger. It deliberately never writes to standard output.</summary>
public sealed class FileLoggerProvider(string logDirectory) : ILoggerProvider
{
    private readonly Lock _writeLock = new();

    public ILogger CreateLogger(string categoryName) => new FileLogger(logDirectory, categoryName, _writeLock);

    public void Dispose()
    {
    }

    private sealed class FileLogger(string logDirectory, string categoryName, Lock writeLock) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;

            try
            {
                Directory.CreateDirectory(logDirectory);
                var path = Path.Combine(logDirectory, $"mcp-{DateTime.UtcNow:yyyy-MM-dd}.log");
                var message = $"{DateTimeOffset.UtcNow:O} [{logLevel}] {categoryName}: {formatter(state, exception)}";
                if (exception is not null) message += $"{Environment.NewLine}{exception}";

                lock (writeLock)
                    File.AppendAllText(path, message + Environment.NewLine);
            }
            catch
            {
                // Logging must never break the MCP protocol or an API call.
            }
        }
    }
}
