using System.Collections.Concurrent;

namespace Tusa64.Core.Logging;

public enum LogLevel { Trace, Debug, Info, Warning, Error }

public sealed record LogEntry(DateTimeOffset Timestamp, LogLevel Level, string Category, string Message, string? Exception)
{
    public override string ToString() =>
        $"{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level,-7}] {Category}: {Message}{(Exception is null ? "" : Environment.NewLine + Exception)}";
}

public interface ILogSink
{
    void Write(LogEntry entry);
}

/// <summary>Minimal thread-safe logger used across TUSA64 (no external dependency).</summary>
public interface ILogger
{
    void Log(LogLevel level, string message, Exception? exception = null);
    ILogger ForCategory(string category);
}

public static class LoggerExtensions
{
    public static void Trace(this ILogger l, string m) => l.Log(LogLevel.Trace, m);
    public static void Debug(this ILogger l, string m) => l.Log(LogLevel.Debug, m);
    public static void Info(this ILogger l, string m) => l.Log(LogLevel.Info, m);
    public static void Warn(this ILogger l, string m, Exception? e = null) => l.Log(LogLevel.Warning, m, e);
    public static void Error(this ILogger l, string m, Exception? e = null) => l.Log(LogLevel.Error, m, e);
}

public sealed class LogHub : ILogger
{
    private readonly List<ILogSink> _sinks = new();
    private readonly object _gate = new();
    private readonly string _category;
    private readonly LogHub? _root;

    public LogHub(string category = "TUSA64") { _category = category; }
    private LogHub(LogHub root, string category) { _root = root; _category = category; }

    public LogLevel MinimumLevel { get; set; } = LogLevel.Debug;

    public void AddSink(ILogSink sink)
    {
        var root = _root ?? this;
        lock (root._gate) root._sinks.Add(sink);
    }

    public ILogger ForCategory(string category) => new LogHub(_root ?? this, category);

    public void Log(LogLevel level, string message, Exception? exception = null)
    {
        var root = _root ?? this;
        if (level < root.MinimumLevel) return;
        var entry = new LogEntry(DateTimeOffset.Now, level, _category, message, exception?.ToString());
        ILogSink[] sinks;
        lock (root._gate) sinks = root._sinks.ToArray();
        foreach (var s in sinks)
        {
            try { s.Write(entry); } catch { /* a failing sink must never break the app */ }
        }
    }

    public static ILogger Null { get; } = new LogHub("null") { MinimumLevel = (LogLevel)int.MaxValue };
}

/// <summary>Keeps the last N entries in memory (used by the Logs page and the diagnostics export).</summary>
public sealed class MemoryLogSink : ILogSink
{
    private readonly ConcurrentQueue<LogEntry> _entries = new();
    private readonly int _capacity;
    public MemoryLogSink(int capacity = 5000) => _capacity = capacity;
    public event Action<LogEntry>? EntryWritten;

    public void Write(LogEntry entry)
    {
        _entries.Enqueue(entry);
        while (_entries.Count > _capacity && _entries.TryDequeue(out _)) { }
        EntryWritten?.Invoke(entry);
    }

    public IReadOnlyList<LogEntry> Snapshot() => _entries.ToArray();
}

/// <summary>Appends to a daily rolling log file.</summary>
public sealed class FileLogSink : ILogSink
{
    private readonly string _directory;
    private readonly object _gate = new();

    public FileLogSink(string directory)
    {
        _directory = directory;
        Directory.CreateDirectory(directory);
    }

    public string CurrentFile => Path.Combine(_directory, $"tusa64-{DateTime.Now:yyyyMMdd}.log");

    public void Write(LogEntry entry)
    {
        lock (_gate) File.AppendAllText(CurrentFile, entry + Environment.NewLine);
    }
}
