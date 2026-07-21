using GameMemTool.Models;
using GameMemTool.Native;

namespace GameMemTool.Services;

public static class PointerScanCompareService
{
    private static List<PointerChainInfo>? _snapshotA;
    private static uint _snapshotPid;

    public static void Clear()
    {
        _snapshotA = null;
        _snapshotPid = 0;
    }

    private static void RefreshSession()
    {
        if (!GmeNative.GME_IsAttached())
        {
            Clear();
            return;
        }
        var pid = GmeNative.GME_GetAttachedPid();
        if (_snapshotPid != 0 && pid != _snapshotPid)
            Clear();
    }

    public static async Task<(bool ok, IReadOnlyList<PointerChainInfo> stable, string message)> CaptureSnapshotAAsync(
        ulong target,
        uint maxLevel = 7,
        uint maxOffset = 0xFF,
        CancellationToken ct = default)
    {
        RefreshSession();
        if (!PointerScanService.StartPointerScan(target, maxLevel, maxOffset, staticBase: true))
            return (false, [], $"指针扫描启动失败: {GmeNative.GetLastError()}");

        var results = await PointerScanService.WaitForPointerResultsAsync(ct: ct).ConfigureAwait(false);
        _snapshotA = results.ToList();
        _snapshotPid = GmeNative.GME_GetAttachedPid();
        return (true, _snapshotA, $"快照 A 已保存 {results.Count} 条链（level={maxLevel} offset={maxOffset}）");
    }

    public static async Task<(bool ok, IReadOnlyList<PointerChainInfo> stable, string message)> CompareWithSnapshotBAsync(
        ulong target,
        uint maxLevel = 7,
        uint maxOffset = 0xFF,
        CancellationToken ct = default)
    {
        RefreshSession();
        if (_snapshotA == null || _snapshotA.Count == 0)
            return (false, [], "请先调用 snapshot A（pointer_scan_dual_snapshot phase=snapshot_a）。若已重启请重新 snapshot_a。");

        if (!PointerScanService.StartPointerScan(target, maxLevel, maxOffset, staticBase: true))
            return (false, [], $"快照 B 扫描失败: {GmeNative.GetLastError()}");

        var resultsB = await PointerScanService.WaitForPointerResultsAsync(ct: ct).ConfigureAwait(false);
        var keyA = _snapshotA.Select(ChainKey).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var stable = resultsB.Where(b => keyA.Contains(ChainKey(b))).ToList();
        stable = PointerScanService.RankLocateChains(stable);
        return (true, stable, $"快照对比：A={_snapshotA.Count} B={resultsB.Count} 交集={stable.Count}");
    }

    public static bool TryBuildMod(PointerChainInfo info, GmeValueType valueType, out GameModEntry mod)
    {
        mod = new GameModEntry
        {
            ResolveType = "pointer",
            ValueType = valueType.ToString(),
            Module = info.Chain.ModuleName ?? "",
            BaseOffsetHex = info.Chain.BaseOffset.ToString("X"),
            Offsets = []
        };
        for (var i = 0; i < info.Chain.OffsetCount && i < info.Chain.Offsets.Length; i++)
            mod.Offsets.Add($"0x{info.Chain.Offsets[i]:X}");
        return mod.Offsets.Count > 0 || !string.IsNullOrWhiteSpace(mod.Module);
    }

    private static string ChainKey(PointerChainInfo c)
    {
        var chain = c.Chain;
        var offs = string.Join(",", chain.Offsets.Take((int)chain.OffsetCount).Select(o => o.ToString("X")));
        return $"{chain.ModuleName}|{chain.BaseOffset:X}|{offs}";
    }
}
