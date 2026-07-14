using System.Globalization;
using GameMemTool.Ai;
using GameMemTool.Models;
using GameMemTool.Native;

namespace GameMemTool.Services;

public static class ProfileResolveHelper
{
    public static GmeValueType ParseValueType(string text) => text.ToLowerInvariant() switch
    {
        "byte" => GmeValueType.Byte,
        "int16" => GmeValueType.Int16,
        "int64" => GmeValueType.Int64,
        "float" => GmeValueType.Float,
        "double" => GmeValueType.Double,
        _ => GmeValueType.Int32
    };

    public static bool TryBuildChain(CheatProfile profile, out GmePointerChain chain) =>
        TryBuildChain(profile.Module, profile.BaseOffsetHex, profile.Offsets, out chain);

    public static bool TryBuildChain(GameModEntry mod, out GmePointerChain chain) =>
        TryBuildChain(mod.Module, mod.BaseOffsetHex, mod.Offsets, out chain);

    private static bool TryBuildChain(string? module, string baseOffsetHex, IList<string> offsets, out GmePointerChain chain)
    {
        chain = default;
        chain.ModuleName = module ?? "";
        if (!ulong.TryParse(baseOffsetHex?.Trim().TrimStart('+'), NumberStyles.HexNumber, null, out var baseOff))
            return false;
        chain.BaseOffset = baseOff;
        var arr = new ulong[8];
        var count = 0u;
        foreach (var s in offsets)
        {
            if (count >= 8) break;
            var t = s.Trim().TrimStart('+');
            if (!ulong.TryParse(t, NumberStyles.HexNumber, null, out var off))
                return false;
            arr[count++] = off;
        }
        chain.Offsets = arr;
        chain.OffsetCount = count;
        return true;
    }

    public static bool TryResolveAddress(GameModEntry mod, out ulong address, out string error)
    {
        address = 0;
        error = "";

        if (!GmeNative.GME_IsAttached())
        {
            error = "未附加进程";
            return false;
        }

        var resolveType = mod.ResolveType?.ToLowerInvariant() ?? "static";
        if (resolveType == "pointer")
        {
            if (!TryBuildChain(mod, out var chain))
            {
                error = "指针链格式无效";
                return false;
            }
            if (!GmeNative.GME_ResolvePointerChain(ref chain, out address))
            {
                error = GmeNative.GetLastError();
                return false;
            }
            return true;
        }

        if (resolveType == "aob")
            return TryResolveAob(mod, out address, out error);

        if (string.IsNullOrWhiteSpace(mod.StaticAddress) ||
            !AiResponseParser.TryParseAddress(mod.StaticAddress, out address))
        {
            error = "静态地址无效";
            return false;
        }
        return true;
    }

    public static async Task<(bool ok, ulong address, string error)> TryResolveAddressAsync(
        GameModEntry mod,
        CancellationToken ct = default)
    {
        if (!GmeNative.GME_IsAttached())
            return (false, 0, "未附加进程");

        var resolveType = mod.ResolveType?.ToLowerInvariant() ?? "static";
        if (resolveType == "aob")
        {
            if (string.IsNullOrWhiteSpace(mod.AobPattern))
                return (false, 0, "AOB 特征码为空");

            var module = string.IsNullOrWhiteSpace(mod.Module) ? null : mod.Module;
            var hits = await AobScanCacheService.GetOrScanAsync(mod.AobPattern, module, ct: ct)
                .ConfigureAwait(false);
            if (hits.Count == 0)
                return (false, 0, "AOB 未命中");

            return (true, hits[0].Address + (ulong)mod.AobValueOffset, "");
        }

        if (TryResolveAddress(mod, out var address, out var error))
            return (true, address, "");

        return (false, 0, error);
    }

    public static async Task<(bool ok, string error)> TryWriteModAsync(
        GameModEntry mod,
        CancellationToken ct = default)
    {
        var (resolved, addr, error) = await TryResolveAddressAsync(mod, ct).ConfigureAwait(false);
        if (!resolved) return (false, error);
        if (TryWriteAtAddress(addr, mod, out error)) return (true, "");
        return (false, error);
    }

    public static bool TryResolveAob(GameModEntry mod, out ulong address, out string error)
    {
        address = 0;
        error = "";
        if (string.IsNullOrWhiteSpace(mod.AobPattern))
        {
            error = "AOB 特征码为空";
            return false;
        }

        var module = string.IsNullOrWhiteSpace(mod.Module) ? null : mod.Module;
        var hits = AobScanCacheService.GetOrScanBlocking(mod.AobPattern, module);
        if (hits.Count == 0)
        {
            error = "AOB 未命中";
            return false;
        }

        address = hits[0].Address + (ulong)mod.AobValueOffset;
        return true;
    }

    public static bool TryWriteAtAddress(ulong address, GameModEntry mod, out string error)
    {
        error = "";
        byte[] bytes;
        try
        {
            bytes = GmeNative.ValueToBytes(ParseValueType(mod.ValueType), mod.TargetValue.Trim());
        }
        catch
        {
            error = "目标数值格式无效";
            return false;
        }

        if (!GmeNative.GME_WriteMemory(address, bytes, (uint)bytes.Length))
        {
            error = GmeNative.GetLastError();
            return false;
        }
        return true;
    }

    public static bool TryWriteMod(GameModEntry mod, out string error)
    {
        error = "";
        if (!TryResolveAddress(mod, out var addr, out error))
            return false;
        return TryWriteAtAddress(addr, mod, out error);
    }
}
