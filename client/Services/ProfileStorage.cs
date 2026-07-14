using System.IO;
using System.Text.Json;
using GameMemTool.Models;

namespace GameMemTool.Services;

public static class ProfileStorage
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private static string ProfilesPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GameMemTool", "profiles.json");

    public static List<CheatProfile> LoadAll()
    {
        try
        {
            if (!File.Exists(ProfilesPath)) return [];
            var json = File.ReadAllText(ProfilesPath);
            var file = JsonSerializer.Deserialize<CheatProfileFile>(json, JsonOptions);
            return file?.Profiles ?? [];
        }
        catch
        {
            return [];
        }
    }

    public static void SaveAll(IEnumerable<CheatProfile> profiles)
    {
        var dir = Path.GetDirectoryName(ProfilesPath)!;
        Directory.CreateDirectory(dir);
        var file = new CheatProfileFile { Profiles = profiles.ToList() };
        File.WriteAllText(ProfilesPath, JsonSerializer.Serialize(file, JsonOptions));
    }

    public static void ExportToFile(string path, IEnumerable<CheatProfile> profiles)
    {
        var file = new CheatProfileFile { Profiles = profiles.ToList() };
        File.WriteAllText(path, JsonSerializer.Serialize(file, JsonOptions));
    }

    public static List<CheatProfile> ImportFromFile(string path)
    {
        var json = File.ReadAllText(path);
        var file = JsonSerializer.Deserialize<CheatProfileFile>(json, JsonOptions);
        return file?.Profiles ?? [];
    }
}
