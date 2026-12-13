using System.Globalization;
using System.Text;

namespace CompanyGuard.Service.Logging;

/// <summary>
/// Writes structured single-line log entries to <c>logs/companyguard-yyyyMMdd.log</c>.
/// One file per day, rotated at 10 MB, at most seven files kept. The service has no console,
/// so a file is the only place an administrator can read a history.
/// </summary>
public sealed class FileLoggerProvider : ILoggerProvider
{
    private const long MaximumFileBytes = 10 * 1024 * 1024;
    private const int KeptFiles = 7;

    private readonly string _directory;
    private readonly LogLevel _minimum;
    private readonly Lock _gate = new();
    private StreamWriter? _writer;
    private DateOnly _currentDay;
    private long _currentBytes;

    public FileLoggerProvider(string directory, LogLevel minimum = LogLevel.Information)
    {
        _directory = directory ?? throw new ArgumentNullException(nameof(directory));
        _minimum = minimum;
        Directory.CreateDirectory(_directory);
        CleanupOldFiles();
    }

    public ILogger CreateLogger(string categoryName) => new FileLogger(this, categoryName, _minimum);

    public void Dispose()
    {
        lock (_gate)
        {
            _writer?.Flush();
            _writer?.Dispose();
            _writer = null;
        }
    }

    private void Write(string category, LogLevel level, string message, Exception? exception)
    {
        var line = new StringBuilder(256)
            .Append(DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture))
            .Append(" [").Append(Level(level)).Append("] ")
            .Append(category).Append(" — ")
            .Append(message);
        if (exception is not null)
        {
            line.Append(" | ").Append(exception.GetType().Name).Append(": ").Append(exception.Message);
            if (!string.IsNullOrEmpty(exception.StackTrace))
            {
                line.Append(" | ").Append(exception.StackTrace.ReplaceLineEndings(" "));
            }
        }

        lock (_gate)
        {
            try
            {
                var today = DateOnly.FromDateTime(DateTime.UtcNow);
                if (_writer is null || today != _currentDay || _currentBytes > MaximumFileBytes)
                {
                    _writer?.Dispose();
                    _currentDay = today;
                    var path = Path.Combine(_directory, $"companyguard-{today:yyyyMMdd}.log");
                    _currentBytes = File.Exists(path) ? new FileInfo(path).Length : 0;
                    _writer = new StreamWriter(new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite), Encoding.UTF8);
                }

                var text = line.ToString();
                _writer.WriteLine(text);
                _writer.Flush();
                _currentBytes += text.Length + Environment.NewLine.Length;
            }
            catch (IOException)
            {
                // Logging must never stop the service.
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    private static string Level(LogLevel level) => level switch
    {
        LogLevel.Trace => "TRACE",
        LogLevel.Debug => "DEBUG",
        LogLevel.Information => "INFO",
        LogLevel.Warning => "WARN",
        LogLevel.Error => "ERROR",
        LogLevel.Critical => "CRITICAL",
        _ => "NONE",
    };

    private void CleanupOldFiles()
    {
        try
        {
            var files = Directory.GetFiles(_directory, "companyguard-*.log")
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .Skip(KeptFiles);
            foreach (var file in files)
            {
                File.Delete(file);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private sealed class FileLogger(FileLoggerProvider provider, string category, LogLevel minimum) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => logLevel >= minimum && logLevel != LogLevel.None;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel))
            {
                return;
            }

            provider.Write(category, logLevel, formatter(state, exception), exception);
        }
    }
}
