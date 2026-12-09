using System.Text;

namespace Deskify.Core.Logging;

public enum LogLevel { Debug, Info, Warn, Error }

public static class Log
{
    private static readonly object Gate = new();
    private static string? _dir;
    public static int RetentionDays { get; set; } = 7;
    public static LogLevel MinLevel { get; set; } = LogLevel.Info;

    public static void Initialize(string directory)
    {
        _dir = directory;
        try
        {
            Directory.CreateDirectory(directory);
            Prune();
        }
        catch {  }
    }

    public static void Debug(string source, string message) => Write(LogLevel.Debug, source, message, null);
    public static void Info(string source, string message) => Write(LogLevel.Info, source, message, null);
    public static void Warn(string source, string message, Exception? ex = null) => Write(LogLevel.Warn, source, message, ex);
    public static void Error(string source, string message, Exception? ex = null) => Write(LogLevel.Error, source, message, ex);

    public static string? CurrentFile => _dir is null ? null : Path.Combine(_dir, $"deskify-{DateTime.Now:yyyyMMdd}.log");

    private static void Write(LogLevel level, string source, string message, Exception? ex)
    {
        if (level < MinLevel) return;
        var sb = new StringBuilder()
            .Append(DateTime.Now.ToString("HH:mm:ss.fff")).Append(' ')
            .Append(level.ToString().ToUpperInvariant().PadRight(5)).Append(' ')
            .Append('[').Append(source).Append("] ")
            .Append(message);
        if (ex is not null) sb.AppendLine().Append(ex);
        var line = sb.AppendLine().ToString();
        System.Diagnostics.Debug.Write(line);
        if (CurrentFile is not { } file) return;
        lock (Gate)
        {
            try { File.AppendAllText(file, line, Encoding.UTF8); }
            catch {  }
        }
    }

    private static void Prune()
    {
        if (_dir is null) return;
        var cutoff = DateTime.Now.AddDays(-RetentionDays);
        foreach (var f in Directory.EnumerateFiles(_dir, "deskify-*.log"))
        {
            try { if (File.GetLastWriteTime(f) < cutoff) File.Delete(f); } catch { }
        }
    }
}
