using System.IO;
using System.Text.Json;

namespace GameMemTool.Services;

public class HotkeyBinding
{
    public string Id { get; set; } = "";
    public string Label { get; set; } = "";
    public int Modifiers { get; set; }
    public int Key { get; set; }
}

public static class HotkeySettingsStorage
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string ConfigPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "GameMemTool", "hotkeys.json");

    public static List<HotkeyBinding> GetDefaults() =>
    [
        new HotkeyBinding { Id = "newScan", Label = "新扫描", Modifiers = 6, Key = 0x4E },
        new HotkeyBinding { Id = "aiChat", Label = "AI 助手", Modifiers = 6, Key = 0x41 },
        new HotkeyBinding { Id = "gameModifier", Label = "已存修改器", Modifiers = 6, Key = 0x4D },
    ];

    public static List<HotkeyBinding> Load()
    {
        try
        {
            if (!File.Exists(ConfigPath)) return GetDefaults();
            var json = File.ReadAllText(ConfigPath);
            var list = JsonSerializer.Deserialize<List<HotkeyBinding>>(json);
            if (list == null || list.Count == 0) return GetDefaults();
            MergeDefaults(list);
            RemoveObsolete(list);
            return list;
        }
        catch
        {
            return GetDefaults();
        }
    }

    public static void Save(IEnumerable<HotkeyBinding> bindings)
    {
        var dir = Path.GetDirectoryName(ConfigPath)!;
        Directory.CreateDirectory(dir);
        File.WriteAllText(ConfigPath, JsonSerializer.Serialize(bindings.ToList(), JsonOptions));
    }

    private static void MergeDefaults(List<HotkeyBinding> loaded)
    {
        foreach (var d in GetDefaults())
        {
            if (loaded.All(x => x.Id != d.Id))
                loaded.Add(d);
        }
    }

    private static void RemoveObsolete(List<HotkeyBinding> loaded)
    {
        var valid = GetDefaults().Select(d => d.Id).ToHashSet();
        loaded.RemoveAll(b => !valid.Contains(b.Id));
    }
}
