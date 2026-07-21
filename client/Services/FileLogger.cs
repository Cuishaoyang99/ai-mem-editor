using System.IO;

namespace GameMemTool.Services;

public static class FileLogger
{
    private static readonly object Gate = new();

    private static string LogDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GameMemTool", "logs");

    private static string TodayLogPath =>
        Path.Combine(LogDirectory, $"app-{DateTime.Now:yyyyMMdd}.log");

    public static void LogError(string message, Exception? ex = null)
    {
        var line = ex == null ? $"[ERROR] {message}" : $"[ERROR] {message} | {ex.GetType().Name}: {ex.Message}";
        Append(line);
    }

    public static void LogTool(string toolName, string? detail = null)
    {
        var line = string.IsNullOrWhiteSpace(detail)
            ? $"[TOOL] {toolName}"
            : $"[TOOL] {toolName} | {detail}";
        Append(line);
    }

    public static void LogInfo(string message) => Append($"[INFO] {message}");

    private static void Append(string line)
    {
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(LogDirectory);
                File.AppendAllText(TodayLogPath, $"[{DateTime.Now:HH:mm:ss}] {line}{Environment.NewLine}");
            }
            catch
            {
                // ignore logging failures
            }
        }
    }
}
