using System.IO;
using System.Text;

namespace HOI4SaveEditor.App;

internal static class AppLogger
{
    private const long MaxLogSizeBytes = 5 * 1024 * 1024;
    private static readonly object SyncRoot = new();

    public static string LogDirectory { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "HOI4SaveEditor",
        "logs");

    public static string LogFilePath { get; } = Path.Combine(LogDirectory, "HOI4SaveEditor.log");

    public static void Info(string message, params (string Key, object? Value)[] context) =>
        Write("INFO", message, null, context);

    public static void Error(Exception exception, string message, params (string Key, object? Value)[] context) =>
        Write("ERROR", message, exception, context);

    private static void Write(string level, string message, Exception? exception, params (string Key, object? Value)[] context)
    {
        try
        {
            lock (SyncRoot)
            {
                Directory.CreateDirectory(LogDirectory);
                RotateIfNeeded();

                var builder = new StringBuilder()
                    .Append(DateTimeOffset.Now.ToString("yyyy-MM-dd HH:mm:ss.fff zzz"))
                    .Append(" [")
                    .Append(level)
                    .Append("] pid=")
                    .Append(Environment.ProcessId)
                    .Append(" tid=")
                    .Append(Environment.CurrentManagedThreadId)
                    .Append(' ')
                    .Append(message);

                foreach (var (key, value) in context)
                {
                    builder
                        .Append(' ')
                        .Append(key)
                        .Append('=')
                        .Append(Sanitize(value));
                }

                if (exception is not null)
                {
                    builder
                        .AppendLine()
                        .Append(exception);
                }

                File.AppendAllText(LogFilePath, builder.AppendLine().ToString(), Encoding.UTF8);
            }
        }
        catch
        {
            // Logging must never become the reason the editor crashes.
        }
    }

    private static void RotateIfNeeded()
    {
        var logFile = new FileInfo(LogFilePath);
        if (!logFile.Exists || logFile.Length < MaxLogSizeBytes)
        {
            return;
        }

        var archivePath = Path.Combine(LogDirectory, "HOI4SaveEditor.1.log");
        if (File.Exists(archivePath))
        {
            File.Delete(archivePath);
        }

        File.Move(LogFilePath, archivePath);
    }

    private static string Sanitize(object? value)
    {
        if (value is null)
        {
            return "<null>";
        }

        return value.ToString()?
            .Replace("\r", "\\r", StringComparison.Ordinal)
            .Replace("\n", "\\n", StringComparison.Ordinal)
            ?? string.Empty;
    }
}
