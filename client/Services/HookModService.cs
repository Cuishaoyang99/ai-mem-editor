using GameMemTool.Models;
using GameMemTool.Native;

namespace GameMemTool.Services;

public sealed class HookModService
{
    private MainWindow? _main;
    private SavedGameProfile? _profileSnapshot;

    public void Bind(MainWindow main) => _main = main;

    public IReadOnlyList<string> SyncProfile(string? profileId = null)
    {
        var messages = new List<string>();
        if (_main == null) return messages;
        _profileSnapshot = _main.ResolveModifierProfile();
        if (_profileSnapshot == null) return messages;

        if (!GmeNative.GME_IsAttached())
            return messages;

        var anyHookEnabled = _profileSnapshot.Mods.Any(m =>
            m.Enabled && m.IsAnyHookMod && !AiExperienceService.IsHookBlocked(_profileSnapshot, m));
        if (!anyHookEnabled)
        {
            if (GmeNative.GME_IsHookDllInjected())
                GmeNative.GME_HookRemoveAll();
            return messages;
        }

        foreach (var mod in _profileSnapshot.Mods)
        {
            if (!mod.IsAnyHookMod) continue;
            if (mod.Enabled)
            {
                if (AiExperienceService.IsHookBlocked(_profileSnapshot, mod))
                {
                    messages.Add(
                        $"[SKIP] {ModNameHelper.GetDisplayLabel(mod.Name)} (Hook 曾失败，请在修改器页手动重试)");
                    continue;
                }
                if (!TryApplyHookMod(mod, out var error, manual: false))
                    messages.Add($"[FAIL] {ModNameHelper.GetDisplayLabel(mod.Name)} Hook: {error}");
            }
            else
                TryRemoveHookMod(mod);
        }
        return messages;
    }

    public bool TryApplyHookMod(GameModEntry mod, out string error, bool manual = true)
    {
        error = "";
        if (!mod.IsAnyHookMod)
        {
            error = "非 Hook 修改项";
            return false;
        }
        if (!GmeNative.GME_IsAttached())
        {
            error = "未附加进程";
            return false;
        }

        var profile = _profileSnapshot ?? _main?.ResolveModifierProfile();
        if (!manual && profile != null && AiExperienceService.IsHookBlocked(profile, mod))
        {
            error = "Hook 曾失败，已跳过自动注入";
            return false;
        }

        if (!EnsureInjected(out error, profile, mod))
            return false;

        if (mod.IsHookMultiplyMod && _main != null &&
            GameplayAddressGuard.IsHookMultiplyOnDataAddress(_main, mod, out _))
        {
            error = "禁止对 Found/地址列表中的数据地址使用 hook_multiply（易闪退）。请改用 toggle 或 hook_func。";
            RecordHookFailure(profile, mod, "hook_multiply", error);
            return false;
        }

        var mult = mod.Multiplier <= 0 ? 2f : mod.Multiplier;

        if (mod.IsHookFuncMod)
        {
            if (!ProfileResolveHelper.TryResolveAddress(mod, out var funcAddr, out error))
            {
                RecordHookFailure(profile, mod, "hook_func", error);
                return false;
            }
            var useFloat = string.Equals(mod.ValueType, "Float", StringComparison.OrdinalIgnoreCase);
            var ok = useFloat
                ? GmeNative.GME_HookSetInterceptFloat(funcAddr, mult)
                : GmeNative.GME_HookSetIntercept(funcAddr, mult);
            if (!ok)
            {
                error = GmeNative.GetLastError();
                RecordHookFailure(profile, mod, "hook_func", error);
                return false;
            }
            if (manual && profile != null)
                AiExperienceService.ClearHookBlock(profile, mod.Id);
            return true;
        }

        if (!ProfileResolveHelper.TryResolveAddress(mod, out var addr, out error))
        {
            RecordHookFailure(profile, mod, "hook_multiply", error);
            return false;
        }

        var type = ProfileResolveHelper.ParseValueType(mod.ValueType);
        if (!GmeNative.GME_HookSetMultiply(addr, type, mult))
        {
            error = GmeNative.GetLastError();
            RecordHookFailure(profile, mod, "hook_multiply", error);
            return false;
        }

        if (manual && profile != null)
            AiExperienceService.ClearHookBlock(profile, mod.Id);
        return true;
    }

    public void TryRemoveHookMod(GameModEntry mod)
    {
        if (!mod.IsAnyHookMod || !GmeNative.GME_IsAttached()) return;
        if (ProfileResolveHelper.TryResolveAddress(mod, out var addr, out _))
            GmeNative.GME_HookRemove(addr);
    }

    private static bool EnsureInjected(out string error, SavedGameProfile? profile, GameModEntry? mod)
    {
        error = "";
        if (GmeNative.GME_IsHookDllInjected()) return true;
        var path = GmeNative.ResolveHookDllPath();
        if (!GmeNative.GME_InjectHookDll(path))
        {
            error = "Hook DLL 注入失败: " + GmeNative.GetLastError();
            if (profile != null)
                AiExperienceService.RecordHookFailure(profile, mod, "hook_inject", error);
            return false;
        }
        return true;
    }

    private static void RecordHookFailure(SavedGameProfile? profile, GameModEntry? mod, string category, string message)
    {
        if (profile == null) return;
        AiExperienceService.RecordHookFailure(profile, mod, category, message);
    }
}
