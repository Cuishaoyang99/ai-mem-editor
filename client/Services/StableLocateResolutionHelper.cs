using System.Text.Json;
using GameMemTool.Models;
using GameMemTool.Native;

namespace GameMemTool.Services;

public static class StableLocateResolutionHelper
{
    public static bool WantsUseLastLocate(JsonElement args) =>
        args.TryGetProperty("use_last_locate", out var ul) && ul.ValueKind == JsonValueKind.True;

    public static bool TryResolveFromArgs(
        JsonElement args,
        ulong address,
        GmeValueType valueType,
        out StableAddressLocateResult? result,
        out string? error)
    {
        result = null;
        error = null;

        if (WantsUseLastLocate(args))
        {
            if (StableLocateSessionCache.TryGet(address, valueType, out var cached))
            {
                result = cached;
                return true;
            }

            error = "无 locate 缓存。请先对同一 address 调用 locate_stable_address。";
            return false;
        }

        if (!args.TryGetProperty("resolve_type", out var rtProp) ||
            rtProp.ValueKind != JsonValueKind.String)
            return false;

        var resolveType = rtProp.GetString()?.Trim().ToLowerInvariant() ?? "";
        if (resolveType is not ("pointer" or "aob"))
            return false;

        if (resolveType == "aob")
        {
            var pattern = GetStr(args, "aob_pattern");
            if (string.IsNullOrWhiteSpace(pattern))
            {
                error = "resolve_type=aob 时须传 aob_pattern，或 use_last_locate=true";
                return false;
            }

            var offset = 0;
            if (args.TryGetProperty("aob_value_offset", out var off) && off.TryGetInt32(out var o))
                offset = o;

            result = new StableAddressLocateResult
            {
                Recommended = "aob",
                Pattern = pattern,
                AobValueOffset = offset,
                Confidence = "high",
                ModuleHint = GetStr(args, "module"),
                Reason = "使用传入的 AOB 参数（跳过重复 locate）"
            };
            return true;
        }

        var baseHex = GetStr(args, "base_offset_hex");
        if (string.IsNullOrWhiteSpace(baseHex))
        {
            error = "resolve_type=pointer 时须传 base_offset_hex 与 offsets，或 use_last_locate=true";
            return false;
        }

        if (!args.TryGetProperty("offsets", out var offArr) ||
            offArr.ValueKind != JsonValueKind.Array ||
            offArr.GetArrayLength() == 0)
        {
            error = "resolve_type=pointer 时须传 offsets 数组";
            return false;
        }

        var offsets = offArr.EnumerateArray()
            .Select(e => e.GetString() ?? "")
            .Where(s => !string.IsNullOrWhiteSpace(s))
            .ToList();

        var modDraft = new GameModEntry
        {
            ResolveType = "pointer",
            Module = GetStr(args, "module"),
            BaseOffsetHex = baseHex,
            Offsets = offsets,
            ValueType = valueType.ToString()
        };

        result = new StableAddressLocateResult
        {
            Recommended = "pointer",
            Confidence = "high",
            ModuleHint = modDraft.Module,
            ModDraft = modDraft,
            Reason = "使用传入的 pointer 参数（跳过重复 locate）"
        };
        return true;
    }

    public static void ApplyToMod(GameModEntry mod, StableAddressLocateResult locate)
    {
        if (locate.Recommended == "pointer")
        {
            mod.ResolveType = "pointer";
            mod.StaticAddress = null;
            if (locate.ModDraft != null)
            {
                mod.Module = locate.ModDraft.Module;
                mod.BaseOffsetHex = locate.ModDraft.BaseOffsetHex;
                mod.Offsets = locate.ModDraft.Offsets.ToList();
            }
        }
        else if (locate.Recommended == "aob")
        {
            mod.ResolveType = "aob";
            mod.StaticAddress = null;
            mod.AobPattern = locate.Pattern;
            mod.AobValueOffset = locate.AobValueOffset;
            mod.Module = "";
        }
    }

    private static string GetStr(JsonElement args, string key) =>
        args.TryGetProperty(key, out var p)
            ? p.ValueKind == JsonValueKind.String ? p.GetString() ?? "" : p.ToString()
            : "";
}
