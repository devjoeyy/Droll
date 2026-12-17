namespace Droll.Server;

public sealed class ServerLog : ILoggerProvider
{
    public record Entry(DateTime Time, LogLevel Level, string Source, string Text);

    private const int Capacity = 2000;
    private readonly object _lock = new();
    private readonly Queue<Entry> _entries = new();
    private readonly StreamWriter _file;

    public ServerLog(string dataDirectory)
    {
        var directory = Directory.CreateDirectory(Path.Combine(dataDirectory, "logs"));
        foreach (var old in directory.GetFiles("droll-*.log").OrderByDescending(f => f.Name).Skip(9))
        {
            try { old.Delete(); } catch (IOException) { }
        }
        var path = Path.Combine(directory.FullName, $"droll-{DateTime.Now:yyyyMMdd-HHmmss}-{Environment.ProcessId}.log");
        _file = new StreamWriter(new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.ReadWrite | FileShare.Delete)) { AutoFlush = true };
    }

    public bool Echo { get; set; }
    public long Version { get; private set; }

    public void Info(string source, string text) => Write(LogLevel.Information, source, text);
    public void Warn(string source, string text) => Write(LogLevel.Warning, source, text);
    public void Error(string source, string text, Exception? e = null) => Write(LogLevel.Error, source, e == null ? text : $"{text}: {e.Message}", e);

    public void Write(LogLevel level, string source, string text, Exception? e = null)
    {
        text = text.Trim();
        if (text.Length == 0) return;
        var entry = new Entry(DateTime.Now, level, source, text);
        lock (_lock)
        {
            _entries.Enqueue(entry);
            if (_entries.Count > Capacity) _entries.Dequeue();
            Version++;
            var line = $"{entry.Time:HH:mm:ss.fff} {level,-11} {source,-9} {text}";
            _file.WriteLine(line);
            if (e != null) _file.WriteLine(e);
            if (Echo && level >= LogLevel.Information) Console.WriteLine(line);
        }
    }

    public List<Entry> Snapshot(LogLevel minimum)
    {
        lock (_lock) return [.. _entries.Where(e => e.Level >= minimum)];
    }

    public ILogger CreateLogger(string categoryName) => new Logger(this);
    public void Dispose() { }

    private class Logger(ServerLog log) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Warning;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (!IsEnabled(logLevel)) return;
            var text = formatter(state, exception);
            log.Write(logLevel, "web", exception == null ? text : $"{text} ({exception.Message})", exception);
        }
    }
}
