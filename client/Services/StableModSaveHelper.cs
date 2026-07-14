using GameMemTool.Models;
using GameMemTool.Native;

namespace GameMemTool.Services;

public static class StableModSaveHelper
{
    public static async Task<(bool ok, GameModEntry? mod, string detail)> TryBuildStableModAsync(
        ulong address,
        string valueType,
        string targetValue,
        string name,
        string modKind = "toggle",
        bool continuousApply = true,
        string category = "",
        string? userGoal = null,
        StableAddressLocateResult? prelocated = null,
        CancellationToken ct = default)
    {
        if (!GmeNative.GME_IsAttached())
            return (false, null, "未附加进程");

        var type = ProfileResolveHelper.ParseValueType(valueType);
        StableAddressLocateResult locate;

        if (prelocated != null && prelocated.Recommended != "none")
            locate = prelocated;
        else
        {
            locate = await StableAddressLocator.LocateAsync(address, type, targetValue, null, ct)
                .ConfigureAwait(false);
            if (locate.Recommended != "none")
                StableLocateSessionCache.Store(address, type, locate);
        }

        if (locate.Recommended == "none")
            return (false, null, locate.Reason);

        var mod = locate.ModDraft ?? new GameModEntry();
        mod.Id = Guid.NewGuid().ToString("N");
        mod.Name = ModNameHelper.NormalizeStoredName(name);
        mod.ValueType = valueType;
        mod.TargetValue = targetValue;
        mod.Category = category;
        mod.ModKind = modKind;
        mod.Enabled = false;
        mod.ContinuousApply = continuousApply;
        if (!string.IsNullOrWhiteSpace(userGoal))
            mod.UserGoal = userGoal.Trim();

        StableLocateResolutionHelper.ApplyToMod(mod, locate);

        if (!ProfileResolveHelper.TryResolveAddress(mod, out var resolved, out var resolveErr))
            return (false, null, $"定位验证失败: {resolveErr}");

        var buf = new byte[GmeNative.GME_GetValueTypeSize(type)];
        if (!GmeNative.GME_ReadMemory(resolved, buf, (uint)buf.Length))
            return (false, null, $"解析到 0x{resolved:X} 但读取失败: {GmeNative.GetLastError()}");

        var readBack = FormatValueBytes(buf, type);
        var fromCache = prelocated != null ? "（复用 locate）" : "";
        var detail = $"{locate.Recommended}{fromCache} | {mod.Summary} | 验证读值={readBack} @0x{resolved:X}";
        return (true, mod, detail);
    }

    private static string FormatValueBytes(byte[] buf, GmeValueType type) => type switch
    {
        GmeValueType.Byte => buf.Length > 0 ? buf[0].ToString() : "0",
        GmeValueType.Int16 => buf.Length >= 2 ? BitConverter.ToInt16(buf, 0).ToString() : "?",
        GmeValueType.Int64 => buf.Length >= 8 ? BitConverter.ToInt64(buf, 0).ToString() : "?",
        GmeValueType.Float => buf.Length >= 4 ? BitConverter.ToSingle(buf, 0).ToString("G") : "?",
        GmeValueType.Double => buf.Length >= 8 ? BitConverter.ToDouble(buf, 0).ToString("G") : "?",
        _ => buf.Length >= 4 ? BitConverter.ToInt32(buf, 0).ToString() : "?"
    };
}
