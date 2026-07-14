using GameMemTool.Native;

namespace GameMemTool.Services;

public static class AobScanCacheService
{
    private static uint _sessionPid;
    private static readonly Dictionary<string, List<AobHitInfo>> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static void Clear()
    {
        Cache.Clear();
        _sessionPid = 0;
    }

    public static void RefreshSession()
    {
        if (!GmeNative.GME_IsAttached())
        {
            Clear();
            return;
        }

        var pid = GmeNative.GME_GetAttachedPid();
        if (pid != _sessionPid)
        {
            Cache.Clear();
            _sessionPid = pid;
        }
    }

    private static string CacheKey(string pattern, string? module) =>
        pattern.Trim() + "\0" + (module ?? "");

    public static bool TryGetHits(string pattern, string? module, out IReadOnlyList<AobHitInfo> hits)
    {
        RefreshSession();
        if (Cache.TryGetValue(CacheKey(pattern, module), out var list))
        {
            hits = list;
            return true;
        }

        hits = [];
        return false;
    }

    public static void StoreHits(string pattern, string? module, IReadOnlyList<AobHitInfo> hits)
    {
        RefreshSession();
        Cache[CacheKey(pattern, module)] = hits.ToList();
    }

    public static IReadOnlyList<AobHitInfo> GetOrScanBlocking(string pattern, string? module)
    {
        RefreshSession();
        var key = CacheKey(pattern, module);
        if (Cache.TryGetValue(key, out var cached))
            return cached;

        var modArg = string.IsNullOrWhiteSpace(module) ? null : module;
        GmeNative.GME_ResetAobResults();
        if (!GmeNative.GME_AobScan(pattern, modArg))
            return [];

        while (GmeNative.GME_IsAobScanRunning())
            Thread.Sleep(30);

        var results = CollectFromEngine();
        Cache[key] = results;
        return results;
    }

    public static async Task<IReadOnlyList<AobHitInfo>> GetOrScanAsync(
        string pattern,
        string? module,
        IProgress<float>? progress = null,
        CancellationToken ct = default)
    {
        RefreshSession();
        var key = CacheKey(pattern, module);
        if (Cache.TryGetValue(key, out var cached))
            return cached;

        var modArg = string.IsNullOrWhiteSpace(module) ? null : module;
        GmeNative.GME_ResetAobResults();
        if (!GmeNative.GME_AobScan(pattern, modArg))
            return [];

        while (GmeNative.GME_IsAobScanRunning())
        {
            ct.ThrowIfCancellationRequested();
            if (progress != null && GmeNative.GME_GetAobScanProgress(out var p))
                progress.Report(p);
            await Task.Delay(200, ct).ConfigureAwait(false);
        }

        var results = CollectFromEngine();
        Cache[key] = results;
        return results;
    }

    private static List<AobHitInfo> CollectFromEngine()
    {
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
