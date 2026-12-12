using System.Globalization;
using System.IO.Abstractions;
using Microsoft.Extensions.Logging;
using Relight.Core.Ports;

namespace Relight.Infrastructure;

/// <summary>
/// Writes one line per event to a daily file in Relight's data folder. Logging must never make a
/// command fail, so every write error is swallowed.
/// </summary>
public sealed class FileLog(IFileSystem files, IEnvironment environment, TimeProvider clock) : ILogger
{
    private readonly Lock gate = new();

    /// <inheritdoc />
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    /// <inheritdoc />
    public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;

    /// <inheritdoc />
    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (!IsEnabled(logLevel))
        {
            return;
        }

        var now = clock.GetUtcNow();
        var line = string.Create(CultureInfo.InvariantCulture, $"{now:yyyy-MM-ddTHH:mm:ss.fffZ} {logLevel,-11} {formatter(state, exception)}");
        if (exception is not null)
        {
            line += " | " + exception.GetType().Name + ": " + exception.Message;
        }

        try
        {
            var folder = files.Path.Combine(environment.DataFolder, "logs");
            lock (gate)
            {
                files.Directory.CreateDirectory(folder);
                files.File.AppendAllText(files.Path.Combine(folder, string.Create(CultureInfo.InvariantCulture, $"relight-{now:yyyyMMdd}.log")), line + "\n");
            }
        }
#pragma warning disable CA1031 // A log that cannot be written must not break the command.
        catch (Exception)
#pragma warning restore CA1031
        {
        }
    }
}
