using System.Text;
using GameMemTool.Models;

namespace GameMemTool.Services;

public static class AiExperienceService
{
    private const int MaxEntries = 20;

    public static void Record(SavedGameProfile profile, AiExperienceEntry entry)
    {
        profile.AiExperiences ??= [];
        entry.Timestamp = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

        var modKey = entry.ModId ?? "";
        var idx = profile.AiExperiences.FindIndex(e =>
            string.Equals(e.Category, entry.Category, StringComparison.OrdinalIgnoreCase) &&
            (e.ModId ?? "") == modKey);

        if (idx >= 0)
            profile.AiExperiences[idx] = entry;
        else
            profile.AiExperiences.Insert(0, entry);

        while (profile.AiExperiences.Count > MaxEntries)
            profile.AiExperiences.RemoveAt(profile.AiExperiences.Count - 1);

        PersistProfile(profile);
    }

    public static void RecordHookFailure(
        SavedGameProfile profile,
        GameModEntry? mod,
        string category,
        string message)
    {
        Record(profile, new AiExperienceEntry
        {
            Category = category,
            ModId = mod?.Id,
            Message = message,
            Avoid = "inject_hook_dll, hook_set_multiply, hook_set_intercept, save_gold_mod_pack",
            Prefer = "value, toggle, pointer_scan, aob_scan",
            BlockAutoHook = true
        });
    }

    public static void ClearHookBlock(SavedGameProfile profile, string? modId)
    {
        profile.AiExperiences ??= [];
        var changed = false;
        foreach (var e in profile.AiExperiences)
        {
            if (!e.BlockAutoHook) continue;
            if (modId != null && e.ModId != null && e.ModId != modId) continue;
            e.BlockAutoHook = false;
            changed = true;
        }
        if (changed)
            PersistProfile(profile);
    }

    public static bool IsHookBlocked(SavedGameProfile profile, GameModEntry mod)
    {
        if (!mod.IsAnyHookMod)
            return false;
        if (profile.AiExperiences == null || profile.AiExperiences.Count == 0)
            return false;
        return profile.AiExperiences.Any(e =>
            e.BlockAutoHook &&
            (string.IsNullOrEmpty(e.ModId) || e.ModId == mod.Id));
    }

    public static string FormatForPrompt(SavedGameProfile? profile)
    {
        if (profile?.AiExperiences == null || profile.AiExperiences.Count == 0)
            return "";

        var sb = new StringBuilder("## 本游戏历史失败经验（必读）");
        sb.AppendLine();
        foreach (var e in profile.AiExperiences.OrderByDescending(x => x.Timestamp).Take(10))
        {
            sb.Append($"- [{e.Category}] {e.Message}");
            if (!string.IsNullOrWhiteSpace(e.Avoid))
                sb.Append($" | 避免: {e.Avoid}");
            if (!string.IsNullOrWhiteSpace(e.Prefer))
                sb.Append($" | 优先: {e.Prefer}");
            if (e.BlockAutoHook)
                sb.Append(" | Hook 自动注入已禁用");
            sb.AppendLine();
        }
        return sb.ToString().TrimEnd();
    }

    private static void PersistProfile(SavedGameProfile profile)
    {
        var all = SavedGameStorage.LoadAll();
        var idx = all.FindIndex(g => g.Id == profile.Id);
        if (idx >= 0)
            all[idx] = profile;
        else
            all.Add(profile);
        SavedGameStorage.SaveAll(all);
    }
}
