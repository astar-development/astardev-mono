using Microsoft.Extensions.Logging;

namespace AStarDev.WallhavenScraper.TestsUnit.Settings;

/// <summary>Keeps every log entry: its formatted message and each structured value, so a test can search all of it.</summary>
internal sealed class CapturingLogger<T> : ILogger<T>
{
    public List<string> Entries { get; } = [];

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        Entries.Add(formatter(state, exception));
        if (state is IEnumerable<KeyValuePair<string, object?>> values) Entries.AddRange(values.Select(pair => $"{pair.Key}={pair.Value}"));
    }
}
