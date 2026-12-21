using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;

namespace ParentalControl.Platform;

// The log of the daemon of macOS. launchd opens the file of a daemon's output once, when it starts
// the daemon: a file renamed by newsyslog would go on receiving the log, unseen, until the next
// restart. The protection writes its log itself and keeps the last files: service.log, then
// service.log.1 and older. A log that cannot be written never stops the protection.
public sealed class RotatingFileLoggerProvider(string path) : ILoggerProvider
{
    private readonly Lock _gate = new();
    private StreamWriter? _writer;
    private bool _failing;

    public long MaxBytes { get; init; } = 1024 * 1024;

    // service.log and the older files.
    public int KeptFiles { get; init; } = 5;

    public Func<DateTimeOffset> Now { get; init; } = () => DateTimeOffset.Now;

    // Where a log that cannot be written is reported, once: launchd keeps it in the output.
    public TextWriter Errors { get; init; } = Console.Error;

    public ILogger CreateLogger(string categoryName)
    {
        return new FileLogger(this, categoryName);
    }

    public void Dispose()
    {
        lock (_gate)
        {
            Close();
        }
    }

    private void Write(LogLevel level, string category, string message, Exception? exception)
    {
        var line = new StringBuilder()
            .Append(Now().ToString("yyyy-MM-dd HH:mm:ss ", CultureInfo.InvariantCulture))
            .Append(Label(level))
            .Append(": ")
            .Append(category)
            .Append(": ")
            .Append(message);
        if (exception is not null)
        {
            line.Append('\n').Append(exception);
        }
        line.Append('\n');

        lock (_gate)
        {
            try
            {
                _writer ??= Open();
                if (_writer.BaseStream.Length >= MaxBytes)
                {
                    Close();
                    Rotate();
                    _writer = Open();
                }
                _writer.Write(line.ToString().ReplaceLineEndings("\n"));
                _writer.Flush();
                _failing = false;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Close();
                if (!_failing)
                {
                    _failing = true;
                    Errors.WriteLine($"Could not write the log {path}: {ex.Message}");
                }
            }
        }
    }

    private StreamWriter Open()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var stream = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete);
        return new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    // service.log becomes service.log.1, and so on; the oldest goes away.
    private void Rotate()
    {
        if (KeptFiles <= 1)
        {
            File.Delete(path);
            return;
        }

        File.Delete($"{path}.{KeptFiles - 1}");
        for (var index = KeptFiles - 2; index >= 1; index--)
        {
            if (File.Exists($"{path}.{index}"))
            {
                File.Move($"{path}.{index}", $"{path}.{index + 1}");
            }
        }
        File.Move(path, $"{path}.1");
    }

    private void Close()
    {
        _writer?.Dispose();
        _writer = null;
    }

    // As the console of .NET names the levels.
    private static string Label(LogLevel level)
    {
        return level switch
        {
            LogLevel.Trace => "trce",
            LogLevel.Debug => "dbug",
            LogLevel.Information => "info",
            LogLevel.Warning => "warn",
            LogLevel.Error => "fail",
            _ => "crit"
        };
    }

    private sealed class FileLogger(RotatingFileLoggerProvider provider, string category) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return logLevel != LogLevel.None;
        }

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            if (IsEnabled(logLevel))
            {
                provider.Write(logLevel, category, formatter(state, exception), exception);
            }
        }
    }
}
