using GameMemTool.Models;
using GameMemTool.Native;

namespace GameMemTool.Services;

public class SaveToModRequest
{
    public string Name { get; set; } = "";
    public string Category { get; set; } = "";
    public string ModKind { get; set; } = "value";
    public string TargetValue { get; set; } = "";
    public bool ContinuousApply { get; set; }
    public bool RunPointerScan { get; set; }
    public AddressListItem? SourceItem { get; set; }
    public GameModEntry? Entry { get; set; }
}

public static class SaveToModService
{
    public static string InferModKind(AddressListItem item)
    {
        if (item.ValueType == GmeValueType.Byte)
            return "toggle";
        if (item.ValueType is GmeValueType.Int32 or GmeValueType.Int16)
        {
            if (int.TryParse(item.ValueText.Trim(), out var v) && v is 0 or 1)
                return "toggle";
        }
        return "value";
    }

    public static string InferCategory(string name)
    {
        var n = name.ToLowerInvariant();
        if (n.Contains("金") || n.Contains("钱") || n.Contains("币") || n.Contains("资源"))
            return "资源";
        if (n.Contains("血") || n.Contains("命") || n.Contains("体") || n.Contains("魔"))
            return "玩家";
        if (n.Contains("攻") || n.Contains("防") || n.Contains("伤害") || n.Contains("无敌"))
            return "战斗";
        return "";
    }

    public static GameModEntry BuildEntry(SaveToModRequest request)
    {
        if (request.Entry != null)
        {
            request.Entry.Name = ModNameHelper.NormalizeStoredName(request.Name);
            request.Entry.Category = request.Category.Trim();
            request.Entry.ModKind = NormalizeModKind(request.ModKind);
            request.Entry.TargetValue = request.TargetValue;
            request.Entry.ContinuousApply = request.ContinuousApply;
            return request.Entry;
        }

        var item = request.SourceItem ?? throw new InvalidOperationException("缺少地址来源");
        var modKind = string.IsNullOrWhiteSpace(request.ModKind)
            ? InferModKind(item)
            : NormalizeModKind(request.ModKind);
        var entry = GameModEntry.FromAddressListItem(item);
        entry.Name = ModNameHelper.NormalizeStoredName(request.Name);
        entry.Category = string.IsNullOrWhiteSpace(request.Category)
            ? InferCategory(request.Name)
            : request.Category.Trim();
        entry.ModKind = modKind;
        entry.TargetValue = string.IsNullOrWhiteSpace(request.TargetValue) ? item.ValueText : request.TargetValue;
        entry.ContinuousApply = request.ContinuousApply ||
                                GameModEntry.DefaultContinuousApply(modKind);
        return entry;
    }

    public static async Task<GameModEntry> BuildEntryWithPointerAsync(
        SaveToModRequest request,
        CancellationToken ct = default)
    {
        var entry = BuildEntry(request);
        if (!request.RunPointerScan || request.SourceItem == null)
            return entry;

        var addr = request.SourceItem.Address;
        if (!GmeNative.GME_IsAttached())
            throw new InvalidOperationException("未附加进程");

        if (!PointerScanService.StartPointerScan(addr))
            throw new InvalidOperationException($"pointer 扫描启动失败: {GmeNative.GetLastError()}");

        var results = await PointerScanService.WaitForPointerResultsAsync(ct: ct).ConfigureAwait(false);
        if (results.Count == 0)
            throw new InvalidOperationException("pointer 扫描无结果");

        var chain = results[0].Chain;
        entry.ResolveType = "pointer";
        entry.Module = chain.ModuleName ?? "";
        entry.BaseOffsetHex = chain.BaseOffset.ToString("X");
        entry.StaticAddress = null;
        entry.Offsets = [];
        for (var i = 0; i < chain.OffsetCount && i < chain.Offsets.Length; i++)
            entry.Offsets.Add($"0x{chain.Offsets[i]:X}");
        return entry;
    }

    public static SavedGameProfile GetOrCreateProfile(
        List<SavedGameProfile> games,
        string processName,
        string? displayName = null,
        string? processPathHint = null,
        string? preferredProfileId = null)
    {
        var profile = !string.IsNullOrWhiteSpace(preferredProfileId)
            ? games.FirstOrDefault(g => g.Id == preferredProfileId)
            : null;
        profile ??= games.FirstOrDefault(g =>
            string.Equals(g.ProcessName, processName, StringComparison.OrdinalIgnoreCase));
        if (profile != null)
            return profile;

        profile = new SavedGameProfile
        {
            DisplayName = displayName ?? processName,
            ProcessName = processName,
            ProcessPathHint = processPathHint
        };
        games.Add(profile);
        return profile;
    }

    public static void AddEntryToProfile(SavedGameProfile profile, GameModEntry entry)
    {
        profile.Mods ??= [];
        ModHotkeyDefaults.ApplyIfMissing(entry, profile.Mods);
        profile.Mods.RemoveAll(m => m.Id == entry.Id ||
            (!string.IsNullOrWhiteSpace(entry.Name) && m.Name == entry.Name) ||
            (entry.ResolveType == "static" && m.ResolveType == "static" &&
             !string.IsNullOrWhiteSpace(entry.StaticAddress) &&
             m.StaticAddress == entry.StaticAddress));
        profile.Mods.Add(entry);
    }

    public static SavedGameProfile PersistMod(
        MainWindow main,
        SavedGameProfile profile,
        GameModEntry entry,
        List<SavedGameProfile>? games = null)
    {
        AddEntryToProfile(profile, entry);
        var all = games ?? SavedGameStorage.LoadAll();
        var idx = all.FindIndex(g => g.Id == profile.Id);
        if (idx >= 0) all[idx] = profile;
        else all.Add(profile);
        SavedGameStorage.SaveAll(all);
        var profileId = profile.Id;
        RunOnUiThread(main, () =>
        {
            main.ReloadModHotkeys();
            main.NotifyModFreeze(profileId);
            main.NotifyModifierPagesChanged(profileId);
            main.SetActiveModifierProfile(profileId);
        });
        return profile;
    }

    public static SavedGameProfile SaveToProfile(
        MainWindow main,
        SaveToModRequest request,
        string processName,
        string? displayName = null,
        string? processPathHint = null)
    {
        if (string.IsNullOrWhiteSpace(processName))
            throw new InvalidOperationException("未指定进程名");

        var entry = BuildEntry(request);
        var games = SavedGameStorage.LoadAll();
        var profile = GetOrCreateProfile(games, processName, displayName, processPathHint, main.ActiveModifierProfileId);
        return PersistMod(main, profile, entry, games);
    }

    public static async Task<SavedGameProfile> SaveToProfileAsync(
        MainWindow main,
        SaveToModRequest request,
        string processName,
        string? displayName = null,
        string? processPathHint = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(processName))
            throw new InvalidOperationException("未指定进程名");

        var entry = await BuildEntryWithPointerAsync(request, ct).ConfigureAwait(true);
        var games = SavedGameStorage.LoadAll();
        var profile = GetOrCreateProfile(games, processName, displayName, processPathHint, main.ActiveModifierProfileId);
        return PersistMod(main, profile, entry, games);
    }

    public static void SaveProfile(SavedGameProfile profile, MainWindow? main = null)
    {
        var games = SavedGameStorage.LoadAll();
        var idx = games.FindIndex(g => g.Id == profile.Id);
        if (idx >= 0) games[idx] = profile;
        else games.Add(profile);
        SavedGameStorage.SaveAll(games);
        if (main != null)
        {
            var profileId = profile.Id;
            RunOnUiThread(main, () =>
            {
                main.ReloadModHotkeys();
                main.NotifyModFreeze(profileId);
                main.NotifyModifierPagesChanged(profileId);
            });
        }
    }

    private static void RunOnUiThread(MainWindow main, Action action)
    {
        if (main.Dispatcher.CheckAccess()) action();
        else main.Dispatcher.Invoke(action);
    }

    public static string NormalizeModKind(string kind) => kind.ToLowerInvariant() switch
    {
        "toggle" => "toggle",
        "hook_multiply" or "hook" => "hook_multiply",
        "hook_func" => "hook_func",
        _ => "value"
    };

    public static bool DefaultContinuousForKind(string modKind) =>
        GameModEntry.DefaultContinuousApply(modKind);

    public static IReadOnlyList<string> CollectCategories(SavedGameProfile? profile)
    {
        var defaults = new[] { "玩家", "资源", "战斗", "移动", "其他" };
        if (profile?.Mods == null || profile.Mods.Count == 0)
            return defaults;
        return profile.Mods
            .Select(m => m.Category?.Trim())
            .Where(c => !string.IsNullOrWhiteSpace(c))
            .Select(c => c!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Concat(defaults)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }
}
