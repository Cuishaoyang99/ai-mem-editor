using System.IO;
using System.Text.Json;

namespace GameMemTool.Services;

public class AppSettings
{
    public int FreezeIntervalMs { get; set; } = 300;
}

public static class AppSettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private static AppSettings _cached = new();

    private static string SettingsPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GameMemTool", "settings.json");

    public static AppSettings Load()
    {
        try
        {
            if (!File.Exists(SettingsPath))
                return _cached = new AppSettings();
            var json = File.ReadAllText(SettingsPath);
            _cached = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            if (_cached.FreezeIntervalMs < 100)
                _cached.FreezeIntervalMs = 100;
            return _cached;
        }
        catch
        {
            return _cached = new AppSettings();
        }
    }

    public static int FreezeIntervalMs => Load().FreezeIntervalMs;
}
