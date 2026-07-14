using System.IO;
using System.Text.Json;

namespace GameMemTool.Services;

public class AiConfig
{
    public string ApiKey { get; set; } = "";
    public string Model { get; set; } = "deepseek-chat";
    public string BaseUrl { get; set; } = "https://api.deepseek.com";
    public string ProxyUrl { get; set; } = "";
    public int MaxFoundSamples { get; set; } = 80;
    public int MaxToolRounds { get; set; } = 32;
    public bool UseTwoPhasePlan { get; set; }
    public bool AiPanelVisible { get; set; } = true;
    public double AiPanelWidth { get; set; } = 420;
    public double AiPanelHeight { get; set; } = 220;
}

public static class AiConfigStorage
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private static string StoragePath =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "GameMemTool",
            "ai_config.json");

    public static AiConfig Load()
    {
        try
        {
            if (!File.Exists(StoragePath))
                return new AiConfig();
            return JsonSerializer.Deserialize<AiConfig>(File.ReadAllText(StoragePath)) ?? new AiConfig();
        }
        catch
        {
            return new AiConfig();
        }
    }

    public static void Save(AiConfig config)
    {
        var dir = Path.GetDirectoryName(StoragePath)!;
        Directory.CreateDirectory(dir);
        File.WriteAllText(StoragePath, JsonSerializer.Serialize(config, JsonOptions));
    }

    public static bool IsConfigured()
    {
        var cfg = Load();
        return !string.IsNullOrWhiteSpace(cfg.ApiKey);
    }
}
