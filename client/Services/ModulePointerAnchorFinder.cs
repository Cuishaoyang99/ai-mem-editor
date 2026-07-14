using GameMemTool.Models;
using GameMemTool.Native;

namespace GameMemTool.Services;

/// <summary>堆地址在模块内的直接上级指针槽（GameAssembly 等静态字段）。</summary>
public sealed class ModulePointerAnchor
{
    public ulong SlotAddress { get; init; }
    public string ModuleName { get; init; } = "";
    public PointerChainInfo Chain { get; init; } = null!;
}

public static class ModulePointerAnchorFinder
{
    private const uint AnchorScanMaxLevel = 1;
    private const uint AnchorScanMaxOffset = 32768;

    /// <summary>对堆目标做浅层 pointer 扫描，找模块内指向它的静态槽位。</summary>
    public static async Task<ModulePointerAnchor?> FindAsync(
        ulong heapTarget,
        GmeValueType valueType,
        string? verifyHint,
        CancellationToken ct = default)
    {
        if (!GmeNative.GME_IsAttached()) return null;

        if (!PointerScanService.StartPointerScan(
                heapTarget, AnchorScanMaxLevel, AnchorScanMaxOffset, staticBase: true))
            return null;

        var results = await PointerScanService.WaitForPointerResultsAsync(ct: ct).ConfigureAwait(false);
        if (results.Count == 0) return null;

        var ranked = PointerScanService.RankLocateChains(results);
        foreach (var info in ranked)
        {
            ct.ThrowIfCancellationRequested();
            if (!TryBuildModFromChain(info, valueType, out var mod)) continue;
            if (!ProfileResolveHelper.TryResolveAddress(mod, out var resolved, out _)) continue;
            if (resolved != heapTarget) continue;
            if (!StableAddressLocator.VerifyReadValuePublic(resolved, valueType, verifyHint, out _)) continue;
            if (!TryResolveSlotAddress(info, out var slot)) continue;

            return new ModulePointerAnchor
            {
                SlotAddress = slot,
                ModuleName = info.Chain.ModuleName ?? "",
                Chain = info
            };
        }

        return null;
    }

    private static bool TryBuildModFromChain(PointerChainInfo info, GmeValueType valueType, out GameModEntry mod)
    {
        mod = new GameModEntry
        {
            ResolveType = "pointer",
            ValueType = valueType.ToString(),
            Module = info.Chain.ModuleName ?? "",
            BaseOffsetHex = info.Chain.BaseOffset.ToString("X"),
            Offsets = []
        };
        var chain = info.Chain;
        for (var i = 0; i < chain.OffsetCount && i < chain.Offsets.Length; i++)
            mod.Offsets.Add($"0x{chain.Offsets[i]:X}");
        return mod.Offsets.Count > 0 || !string.IsNullOrWhiteSpace(mod.Module);
    }

    private static bool TryResolveSlotAddress(PointerChainInfo info, out ulong slot)
    {
        slot = 0;
        var mod = new GameModEntry
        {
            ResolveType = "pointer",
            Module = info.Chain.ModuleName ?? "",
            BaseOffsetHex = info.Chain.BaseOffset.ToString("X"),
            Offsets = []
        };
        return ProfileResolveHelper.TryResolveAddress(mod, out slot, out _);
    }
}
