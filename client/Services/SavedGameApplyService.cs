using GameMemTool.Models;
using GameMemTool.Native;

namespace GameMemTool.Services;

public class SavedGameApplyResult
{
    public int SuccessCount { get; set; }
    public int FailCount { get; set; }
    public List<string> Messages { get; set; } = [];

    public bool AllSucceeded => FailCount == 0 && SuccessCount > 0;
}

public static class SavedGameApplyService
{
    public static bool TryApplyMod(GameModEntry mod, out string error)
    {
        if (mod.IsAnyHookMod)
        {
            error = "Hook 项请通过修改器页或 HookModService 启用";
            return false;
        }
        return ProfileResolveHelper.TryWriteMod(mod, out error);
    }

    public static async Task<(bool ok, string error)> TryApplyModAsync(
        GameModEntry mod,
        CancellationToken ct = default)
    {
        if (mod.IsAnyHookMod)
            return (false, "Hook 项请通过修改器页或 HookModService 启用");
        return await ProfileResolveHelper.TryWriteModAsync(mod, ct).ConfigureAwait(false);
    }

    public static SavedGameApplyResult ApplyEnabled(SavedGameProfile profile) =>
        ApplyMods(profile, profile.Mods.Where(m => m.Enabled));

    public static async Task<SavedGameApplyResult> ApplyEnabledAsync(
        SavedGameProfile profile,
        CancellationToken ct = default)
    {
        var result = new SavedGameApplyResult();
        foreach (var mod in profile.Mods.Where(m => m.Enabled))
        {
            if (mod.IsAnyHookMod)
            {
                result.Messages.Add($"[SKIP] {ModNameHelper.GetDisplayLabel(mod.Name)} (Hook) — 请在修改器页手动启用");
                continue;
            }
            var (ok, error) = await TryApplyModAsync(mod, ct).ConfigureAwait(false);
            if (ok)
            {
                result.SuccessCount++;
                result.Messages.Add($"[OK] {mod.Name} -> {mod.TargetValue}");
            }
            else
            {
                result.FailCount++;
                result.Messages.Add($"[FAIL] {mod.Name}: {error}");
            }
        }
        return result;
    }

    public static SavedGameApplyResult ApplyAll(SavedGameProfile profile) =>
        ApplyMods(profile, profile.Mods);

    private static SavedGameApplyResult ApplyMods(SavedGameProfile profile, IEnumerable<GameModEntry> mods)
    {
        var result = new SavedGameApplyResult();
        foreach (var mod in mods)
        {
            if (mod.IsAnyHookMod)
            {
                if (AiExperienceService.IsHookBlocked(profile, mod))
                {
                    result.Messages.Add(
                        $"[SKIP] {ModNameHelper.GetDisplayLabel(mod.Name)} (Hook 曾失败，请在修改器页手动重试)");
                    continue;
                }
                result.Messages.Add($"[SKIP] {ModNameHelper.GetDisplayLabel(mod.Name)} (Hook) — 请在修改器页启用");
                continue;
            }
            if (ProfileResolveHelper.TryWriteMod(mod, out var error))
            {
                result.SuccessCount++;
                result.Messages.Add($"[OK] {mod.Name} -> {mod.TargetValue}");
            }
            else
            {
                result.FailCount++;
                result.Messages.Add($"[FAIL] {mod.Name}: {error}");
            }
        }
        return result;
    }

    public static void ShowApplySummary(SavedGameApplyResult result)
    {
        var title = result.FailCount == 0 ? "应用完成" : "应用完成（部分失败）";
        System.Windows.MessageBox.Show(
            string.Join("\n", result.Messages),
            title,
            System.Windows.MessageBoxButton.OK,
            result.FailCount == 0 ? System.Windows.MessageBoxImage.Information : System.Windows.MessageBoxImage.Warning);
    }
}
