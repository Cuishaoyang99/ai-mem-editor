using GameMemTool.Native;

namespace GameMemTool.Services;

public class PointerChainInfo
{
    public GmePointerChain Chain { get; init; }
    public string ChainText { get; init; } = "";
    public string OffsetsText { get; init; } = "";

    public static PointerChainInfo From(GmePointerChain chain)
    {
        var offsets = chain.Offsets ?? new ulong[8];
        var offParts = new List<string>();
        for (var i = 0; i < chain.OffsetCount && i < offsets.Length; i++)
            offParts.Add($"+0x{offsets[i]:X}");
        var chainText = string.IsNullOrEmpty(chain.ModuleName)
            ? $"0x{chain.BaseOffset:X}"
            : $"{chain.ModuleName}+0x{chain.BaseOffset:X}";
        return new PointerChainInfo
        {
            Chain = chain,
            ChainText = chainText,
            OffsetsText = string.Join(" ", offParts)
        };
    }
}

public class AobHitInfo
{
    public ulong Address { get; init; }
    public string ModuleName { get; init; } = "";
    public ulong ModuleOffset { get; init; }
}

public static class PointerScanService
{
    public const uint LocateDefaultMaxLevel = 8;
    public const uint LocateDefaultMaxOffset = 32768;

    public static bool StartPointerScan(ulong target, uint maxLevel = 4, uint maxOffset = 4096, bool staticBase = true)
    {
        GmeNative.GME_ResetPointerResults();
        return GmeNative.GME_PointerScan(target, maxLevel, maxOffset, staticBase);
    }

    public static async Task<IReadOnlyList<PointerChainInfo>> WaitForPointerResultsAsync(
        IProgress<float>? progress = null, CancellationToken ct = default)
    {
        while (GmeNative.GME_IsPointerScanRunning())
        {
            ct.ThrowIfCancellationRequested();
            if (GmeNative.GME_GetPointerScanProgress(out var p))
                progress?.Report(p);
            await Task.Delay(200, ct).ConfigureAwait(false);
        }

        var results = new List<PointerChainInfo>();
        if (!GmeNative.GME_GetPointerChainCount(out var count)) return results;
        for (uint i = 0; i < count; i++)
        {
            if (!GmeNative.GME_GetPointerChain(i, out var chain)) continue;
            results.Add(PointerChainInfo.From(chain));
        }
        return results;
    }

    /// <summary>locate 用：优先 GameAssembly / UnityPlayer，丢弃无模块名的链。</summary>
    public static List<PointerChainInfo> RankLocateChains(
        IReadOnlyList<PointerChainInfo> chains,
        string? processExeName = null)
    {
        return chains
            .Where(c => !string.IsNullOrWhiteSpace(c.Chain.ModuleName))
            .OrderBy(c => GetModulePriorityScore(c.Chain.ModuleName, processExeName))
            .ThenBy(c => c.Chain.OffsetCount)
            .ToList();
    }

    private static int GetModulePriorityScore(string? moduleName, string? processExeName)
    {
        if (string.IsNullOrWhiteSpace(moduleName)) return 100;
        var n = moduleName.AsSpan();
        var file = n;
        var slash = moduleName.LastIndexOfAny(['\\', '/']);
        if (slash >= 0 && slash < moduleName.Length - 1)
            file = moduleName.AsSpan(slash + 1);

        if (file.Contains("GameAssembly", StringComparison.OrdinalIgnoreCase)) return 0;
        if (file.Contains("UnityPlayer", StringComparison.OrdinalIgnoreCase)) return 1;
        if (!string.IsNullOrWhiteSpace(processExeName) &&
            file.Equals(processExeName.AsSpan(), StringComparison.OrdinalIgnoreCase))
            return 2;
        if (file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
            file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            return 3;
        return 50;
    }

    public static async Task<IReadOnlyList<AobHitInfo>> RunAobScanAsync(
        string pattern,
        string? module = null,
        IProgress<float>? progress = null,
        CancellationToken ct = default) =>
        await AobScanCacheService.GetOrScanAsync(pattern, module, progress, ct).ConfigureAwait(false);

    public static bool StartAobScan(string pattern, string? module = null)
    {
        GmeNative.GME_ResetAobResults();
        return GmeNative.GME_AobScan(pattern, string.IsNullOrWhiteSpace(module) ? null : module);
    }

    public static async Task<IReadOnlyList<AobHitInfo>> WaitForAobResultsAsync(
        IProgress<float>? progress = null, CancellationToken ct = default)
    {
        while (GmeNative.GME_IsAobScanRunning())
        {
            ct.ThrowIfCancellationRequested();
            if (GmeNative.GME_GetAobScanProgress(out var p))
                progress?.Report(p);
            await Task.Delay(200, ct).ConfigureAwait(false);
        }

        var results = new List<AobHitInfo>();
        if (!GmeNative.GME_GetAobResultCount(out var count)) return results;
        for (uint i = 0; i < count; i++)
        {
            if (!GmeNative.GME_GetAobResult(i, out var r)) continue;
            results.Add(new AobHitInfo
            {
                Address = r.Address,
                ModuleName = r.ModuleName ?? "",
                ModuleOffset = r.ModuleOffset
            });
        }
        return results;
    }
}
