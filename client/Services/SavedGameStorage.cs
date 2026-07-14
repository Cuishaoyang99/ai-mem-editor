using System.IO;
using System.Text.Json;
using GameMemTool.Models;

namespace GameMemTool.Services;

public static class SavedGameStorage
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private static List<SavedGameProfile>? _cache;
    private static string? _lastLoadError;

    public static event Action<string>? LoadFailed;

    public static string? LastLoadError => _lastLoadError;

    private static string StoragePath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GameMemTool", "saved_games.json");

    public static List<SavedGameProfile> LoadAll(bool forceReload = false)
    {
        if (!forceReload && _cache != null)
            return _cache;

        try
        {
            _lastLoadError = null;
            if (!File.Exists(StoragePath))
            {
                _cache = [];
                return _cache;
            }

            var json = File.ReadAllText(StoragePath);
            var file = JsonSerializer.Deserialize<SavedGameFile>(json, JsonOptions) ?? new SavedGameFile();
            var games = file.Games ?? [];
            var migrated = false;
            if (file.SchemaVersion < 2)
            {
                foreach (var g in games)
                {
                    foreach (var mod in g.Mods ?? [])
                        mod.ContinuousApply = GameModEntry.DefaultContinuousApply(mod.ModKind);
                }
                file.SchemaVersion = 2;
                migrated = true;
            }
            if (file.SchemaVersion < 3)
            {
                foreach (var g in games)
                    g.AiExperiences ??= [];
                file.SchemaVersion = 3;
                migrated = true;
            }
            foreach (var g in games)
            {
                g.Mods ??= [];
                g.AiExperiences ??= [];
                foreach (var mod in g.Mods)
                {
                    if (string.IsNullOrWhiteSpace(mod.Id))
                    {
                        mod.Id = Guid.NewGuid().ToString("N");
                        migrated = true;
                    }
                    if (string.IsNullOrWhiteSpace(mod.ModKind))
                        mod.ModKind = "value";
                    if (ModNameHelper.LooksLikeAddress(mod.Name))
                    {
                        mod.Name = "";
                        migrated = true;
                    }
                }
            }
            if (migrated)
            {
                file.Games = games;
                WriteAtomic(file);
            }

            _cache = games;
            return _cache;
        }
        catch (Exception ex)
        {
            _lastLoadError = ex.Message;
            LoadFailed?.Invoke(ex.Message);
            if (_cache != null)
                return _cache;
            return [];
        }
    }

    public static void SaveAll(IEnumerable<SavedGameProfile> games)
    {
        var list = games.ToList();
        var file = new SavedGameFile { SchemaVersion = 3, Games = list };
        WriteAtomic(file);
        _cache = list;
        _lastLoadError = null;
    }

    public static void InvalidateCache() => _cache = null;

    public static SavedGameProfile? FindById(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        return LoadAll().FirstOrDefault(g => g.Id == id);
    }

    public static SavedGameProfile? FindByProcessName(string processName, string? preferredProfileId = null)
    {
        if (string.IsNullOrWhiteSpace(processName)) return null;
        var matches = LoadAll()
            .Where(g => string.Equals(g.ProcessName, processName, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (matches.Count == 0) return null;
        if (!string.IsNullOrWhiteSpace(preferredProfileId))
        {
            var preferred = matches.FirstOrDefault(g => g.Id == preferredProfileId);
            if (preferred != null) return preferred;
        }
        return matches[0];
    }

    public static SavedGameProfile? FindByProcessOrDisplayName(string name, string? preferredProfileId = null)
    {
        if (string.IsNullOrWhiteSpace(name)) return null;
        var byProcess = FindByProcessName(name, preferredProfileId);
        if (byProcess != null) return byProcess;

        var matches = LoadAll()
            .Where(g => string.Equals(g.DisplayName, name, StringComparison.OrdinalIgnoreCase))
            .ToList();
        if (matches.Count == 0) return null;
        if (!string.IsNullOrWhiteSpace(preferredProfileId))
        {
            var preferred = matches.FirstOrDefault(g => g.Id == preferredProfileId);
            if (preferred != null) return preferred;
        }
        return matches[0];
    }

    public static bool ProcessNameExists(string processName, string? excludeProfileId = null)
    {
        if (string.IsNullOrWhiteSpace(processName)) return false;
        return LoadAll().Any(g =>
            g.Id != excludeProfileId &&
            string.Equals(g.ProcessName, processName, StringComparison.OrdinalIgnoreCase));
    }

    public static void ExportToFile(string path, IEnumerable<SavedGameProfile> games)
    {
        var list = games.ToList();
        if (list.Count == 0)
            throw new InvalidOperationException("没有可导出的游戏配置");
        var file = new SavedGameFile { SchemaVersion = 3, Games = list };
        File.WriteAllText(path, JsonSerializer.Serialize(file, JsonOptions));
    }

    public static List<SavedGameProfile> ImportFromFile(string path)
    {
        var json = File.ReadAllText(path);
        var file = JsonSerializer.Deserialize<SavedGameFile>(json, JsonOptions) ?? new SavedGameFile();
        var games = file.Games ?? [];
        if (games.Count == 0)
            throw new InvalidOperationException("文件中没有游戏配置");
        foreach (var g in games)
            PrepareImportedProfile(g, regenerateIds: true);
        return games;
    }

    public static int MergeImported(IEnumerable<SavedGameProfile> imported)
    {
        var incoming = imported.ToList();
        if (incoming.Count == 0) return 0;

        var all = LoadAll(forceReload: true).ToList();
        foreach (var g in incoming)
        {
            PrepareImportedProfile(g, regenerateIds: true);
            DisambiguateDisplayName(g, all);
            all.Add(g);
        }

        SaveAll(all);
        return incoming.Count;
    }

    private static void PrepareImportedProfile(SavedGameProfile profile, bool regenerateIds)
    {
        if (regenerateIds)
            profile.Id = Guid.NewGuid().ToString("N");
        profile.Mods ??= [];
        profile.AiExperiences ??= [];
        foreach (var mod in profile.Mods)
        {
            if (regenerateIds || string.IsNullOrWhiteSpace(mod.Id))
                mod.Id = Guid.NewGuid().ToString("N");
            if (string.IsNullOrWhiteSpace(mod.ModKind))
                mod.ModKind = "value";
            mod.ContinuousApply = GameModEntry.DefaultContinuousApply(mod.ModKind);
            if (ModNameHelper.LooksLikeAddress(mod.Name))
                mod.Name = "";
        }
    }

    private static void DisambiguateDisplayName(SavedGameProfile profile, List<SavedGameProfile> existing)
    {
        var nameTaken = existing.Any(g =>
            string.Equals(g.DisplayName, profile.DisplayName, StringComparison.OrdinalIgnoreCase));
        var processTaken = !string.IsNullOrWhiteSpace(profile.ProcessName) &&
            existing.Any(g => string.Equals(g.ProcessName, profile.ProcessName, StringComparison.OrdinalIgnoreCase));

        if (!nameTaken && !processTaken) return;

        var baseName = string.IsNullOrWhiteSpace(profile.DisplayName)
            ? profile.ProcessName
            : profile.DisplayName;
        if (string.IsNullOrWhiteSpace(baseName))
            baseName = "导入的游戏";

        var candidate = processTaken ? $"{baseName} (导入)" : baseName;
        if (!existing.Any(g => string.Equals(g.DisplayName, candidate, StringComparison.OrdinalIgnoreCase)))
        {
            profile.DisplayName = candidate;
            return;
        }

        for (var i = 2; i < 100; i++)
        {
            candidate = $"{baseName} ({i})";
            if (!existing.Any(g => string.Equals(g.DisplayName, candidate, StringComparison.OrdinalIgnoreCase)))
            {
                profile.DisplayName = candidate;
                return;
            }
        }

        profile.DisplayName = $"{baseName} ({DateTime.Now:yyyyMMddHHmmss})";
    }

    private static void WriteAtomic(SavedGameFile file)
    {
        var dir = Path.GetDirectoryName(StoragePath)!;
        Directory.CreateDirectory(dir);
        var json = JsonSerializer.Serialize(file, JsonOptions);
        var temp = StoragePath + ".tmp";
        File.WriteAllText(temp, json);
        File.Move(temp, StoragePath, overwrite: true);
    }
}
