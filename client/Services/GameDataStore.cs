using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace GameMemTool.Services;

public class SavedPointerEntry
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    [JsonPropertyName("module")]
    public string Module { get; set; } = "";

    [JsonPropertyName("baseOffset")]
    public string BaseOffset { get; set; } = "0";

    [JsonPropertyName("offsets")]
    public List<string> Offsets { get; set; } = [];

    [JsonPropertyName("score")]
    public int Score { get; set; }

    [JsonPropertyName("purpose")]
    public string Purpose { get; set; } = "";

    [JsonPropertyName("notes")]
    public string Notes { get; set; } = "";

    [JsonPropertyName("savedAt")]
    public long SavedAt { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
}

public class StructFieldDef
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("offset")]
    public string Offset { get; set; } = "0x0";

    [JsonPropertyName("type")]
    public string Type { get; set; } = "Int32";
}

public class StructTemplate
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("fields")]
    public List<StructFieldDef> Fields { get; set; } = [];

    [JsonPropertyName("notes")]
    public string Notes { get; set; } = "";
}

public class SavedCoordEntry
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("templateId")]
    public string? TemplateId { get; set; }

    [JsonPropertyName("baseAddress")]
    public string? BaseAddress { get; set; }

    [JsonPropertyName("xOffset")]
    public string XOffset { get; set; } = "0x0";

    [JsonPropertyName("yOffset")]
    public string YOffset { get; set; } = "0x4";

    [JsonPropertyName("zOffset")]
    public string ZOffset { get; set; } = "0x8";

    [JsonPropertyName("xAddress")]
    public string? XAddress { get; set; }

    [JsonPropertyName("yAddress")]
    public string? YAddress { get; set; }

    [JsonPropertyName("zAddress")]
    public string? ZAddress { get; set; }
}

public class ModPackEntry
{
    [JsonPropertyName("id")]
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("modIds")]
    public List<string> ModIds { get; set; } = [];
}

public class ScanHistoryEntry
{
    [JsonPropertyName("mode")]
    public string Mode { get; set; } = "";

    [JsonPropertyName("valueType")]
    public string ValueType { get; set; } = "";

    [JsonPropertyName("value")]
    public string Value { get; set; } = "";

    [JsonPropertyName("flags")]
    public uint Flags { get; set; }

    [JsonPropertyName("resultCount")]
    public uint ResultCount { get; set; }

    [JsonPropertyName("timestamp")]
    public long Timestamp { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
}

public class PointerListFile
{
    [JsonPropertyName("pointers")]
    public List<SavedPointerEntry> Pointers { get; set; } = [];
}

public class StructListFile
{
    [JsonPropertyName("templates")]
    public List<StructTemplate> Templates { get; set; } = [];
}

public class CoordListFile
{
    [JsonPropertyName("coords")]
    public List<SavedCoordEntry> Coords { get; set; } = [];
}

public class ModPackListFile
{
    [JsonPropertyName("packs")]
    public List<ModPackEntry> Packs { get; set; } = [];
}

public class ScanHistoryFile
{
    [JsonPropertyName("entries")]
    public List<ScanHistoryEntry> Entries { get; set; } = [];
}

public class GameModsMirrorFile
{
    [JsonPropertyName("profileId")]
    public string? ProfileId { get; set; }

    [JsonPropertyName("linkedAt")]
    public long LinkedAt { get; set; }
}

/// <summary>每游戏独立目录：%AppData%/GameMemTool/game/&lt;sanitizedExeName&gt;/</summary>
public static class GameDataStore
{
    private const int MaxScanHistory = 50;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public static string AppRoot =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GameMemTool");

    public static string SanitizeExeName(string processName)
    {
        if (string.IsNullOrWhiteSpace(processName)) return "unknown";
        var name = processName.Trim();
        foreach (var c in Path.GetInvalidFileNameChars())
            name = name.Replace(c, '_');
        return string.IsNullOrWhiteSpace(name) ? "unknown" : name;
    }

    public static string GetGameDirectory(string processName)
    {
        var dir = Path.Combine(AppRoot, "game", SanitizeExeName(processName));
        Directory.CreateDirectory(dir);
        return dir;
    }

    private static string FilePath(string processName, string fileName) =>
        Path.Combine(GetGameDirectory(processName), fileName);

    private static T LoadFile<T>(string path, Func<T> empty) where T : class
    {
        try
        {
            if (!File.Exists(path)) return empty();
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<T>(json, JsonOptions) ?? empty();
        }
        catch
        {
            return empty();
        }
    }

    private static void SaveFile<T>(string path, T data)
    {
        var dir = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(dir);
        var json = JsonSerializer.Serialize(data, JsonOptions);
        var temp = path + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, path, overwrite: true);
    }

    public static List<SavedPointerEntry> LoadPointers(string processName)
    {
        var file = LoadFile(FilePath(processName, "pointers.json"), () => new PointerListFile());
        return file.Pointers ?? [];
    }

    public static void SavePointers(string processName, List<SavedPointerEntry> pointers) =>
        SaveFile(FilePath(processName, "pointers.json"), new PointerListFile { Pointers = pointers });

    public static List<StructTemplate> LoadStructTemplates(string processName)
    {
        var file = LoadFile(FilePath(processName, "structs.json"), () => new StructListFile());
        return file.Templates ?? [];
    }

    public static void SaveStructTemplates(string processName, List<StructTemplate> templates) =>
        SaveFile(FilePath(processName, "structs.json"), new StructListFile { Templates = templates });

    public static List<SavedCoordEntry> LoadCoords(string processName)
    {
        var file = LoadFile(FilePath(processName, "coords.json"), () => new CoordListFile());
        return file.Coords ?? [];
    }

    public static void SaveCoords(string processName, List<SavedCoordEntry> coords) =>
        SaveFile(FilePath(processName, "coords.json"), new CoordListFile { Coords = coords });

    public static List<ModPackEntry> LoadModPacks(string processName)
    {
        var file = LoadFile(FilePath(processName, "packs.json"), () => new ModPackListFile());
        return file.Packs ?? [];
    }

    public static void SaveModPacks(string processName, List<ModPackEntry> packs) =>
        SaveFile(FilePath(processName, "packs.json"), new ModPackListFile { Packs = packs });

    public static void LinkModsProfile(string processName, string profileId)
    {
        SaveFile(FilePath(processName, "mods.json"), new GameModsMirrorFile
        {
            ProfileId = profileId,
            LinkedAt = DateTimeOffset.UtcNow.ToUnixTimeSeconds()
        });
    }

    public static void RecordScanHistory(string processName, ScanHistoryEntry entry)
    {
        if (string.IsNullOrWhiteSpace(processName)) return;
        var path = FilePath(processName, "scan_history.json");
        var file = LoadFile(path, () => new ScanHistoryFile());
        file.Entries ??= [];
        file.Entries.Insert(0, entry);
        if (file.Entries.Count > MaxScanHistory)
            file.Entries = file.Entries.Take(MaxScanHistory).ToList();
        SaveFile(path, file);
    }

    public static List<ScanHistoryEntry> LoadScanHistory(string processName)
    {
        var file = LoadFile(FilePath(processName, "scan_history.json"), () => new ScanHistoryFile());
        return file.Entries ?? [];
    }

    public static void AppendWriteWatchLog(string processName, string line)
    {
        if (string.IsNullOrWhiteSpace(processName)) return;
        var path = Path.Combine(GetGameDirectory(processName), "write_watch.log");
        try
        {
            File.AppendAllText(path, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {line}{Environment.NewLine}");
        }
        catch
        {
            // ignore log failures
        }
    }
}
