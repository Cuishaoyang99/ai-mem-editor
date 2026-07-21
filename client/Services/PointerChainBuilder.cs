using System.Text.Json;
using GameMemTool.Models;
using GameMemTool.Native;

namespace GameMemTool.Services;

public static class PointerChainBuilder
{
    public static PointerChainDraft? BuildFromSession(IReadOnlyList<TraceLevelRecord> levels, InstructionHitAnalysis? staticRoot)
    {
        if (staticRoot?.IsStaticRoot == true &&
            !string.IsNullOrWhiteSpace(staticRoot.StaticModule) &&
            staticRoot.StaticModuleOffset != 0)
        {
            var chain = new PointerChainDraft
            {
                Module = staticRoot.StaticModule,
                BaseOffsetHex = staticRoot.StaticModuleOffset.ToString("X"),
                TraceDepth = levels.Count + 1
            };
            foreach (var lv in levels.OrderBy(l => l.Level))
                chain.Offsets.Add($"0x{lv.FieldOffset:X}");
            return chain;
        }

        if (levels.Count == 0) return null;
        return null;
    }

    public static PointerChainDraft? BuildFromStaticHit(InstructionHitAnalysis hit, IReadOnlyList<TraceLevelRecord> levels)
    {
        if (!hit.IsStaticRoot || string.IsNullOrWhiteSpace(hit.StaticModule)) return null;
        var chain = new PointerChainDraft
        {
            Module = hit.StaticModule,
            BaseOffsetHex = hit.StaticModuleOffset.ToString("X"),
            TraceDepth = levels.Count + 1
        };
        // 从静态根向下：本命中偏移（根→上一层）在前，再按层从高到低到堆字段
        chain.Offsets.Add($"0x{hit.FieldOffset:X}");
        foreach (var lv in levels.OrderByDescending(l => l.Level))
            chain.Offsets.Add($"0x{lv.FieldOffset:X}");
        return chain;
    }

    public static bool TryVerifyChain(PointerChainDraft chain, GmeValueType valueType, ulong expectedHeapAddress, out ulong resolved, out string error)
    {
        resolved = 0;
        error = "";
        var mod = new GameModEntry
        {
            ResolveType = "pointer",
            ValueType = valueType.ToString(),
            Module = chain.Module,
            BaseOffsetHex = chain.BaseOffsetHex,
            Offsets = chain.Offsets.ToList()
        };
        if (!ProfileResolveHelper.TryResolveAddress(mod, out resolved, out error))
            return false;
        return resolved == expectedHeapAddress;
    }

    public static string FormatChain(PointerChainDraft chain)
    {
        var parts = new List<string> { $"{chain.Module}+0x{chain.BaseOffsetHex}" };
        parts.AddRange(chain.Offsets.Select(o => o.StartsWith("0x") ? o : "0x" + o));
        return string.Join(" → ", parts);
    }

    public static string ToNextActionJson(PointerChainDraft chain, GmeValueType valueType) =>
        JsonSerializer.Serialize(new
        {
            resolve_type = "pointer",
            module = chain.Module,
            base_offset_hex = chain.BaseOffsetHex,
            offsets = chain.Offsets,
            value_type = valueType.ToString()
        });

    public static string BuildLuaScript(PointerChainDraft chain, string valueType)
    {
        var offs = chain.Offsets.Select(o => o.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? o : "0x" + o).ToList();
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"-- module={chain.Module} base=0x{chain.BaseOffsetHex} type={valueType}");
        sb.AppendLine($"-- 与引擎一致：每级先 readQword(addr) 再 +offset");
        sb.AppendLine($"local addr = getAddress(\"{chain.Module}\") + 0x{chain.BaseOffsetHex}");
        foreach (var o in offs)
            sb.AppendLine($"addr = readQword(addr) + {o}");
        sb.AppendLine("return addr");
        return sb.ToString().TrimEnd();
    }
}
