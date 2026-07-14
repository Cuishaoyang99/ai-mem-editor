using GameMemTool.Native;

namespace GameMemTool.Services;

/// <summary>会话内 locate_stable_address 结果缓存，避免重复 pointer/AOB 扫描。</summary>
public static class StableLocateSessionCache
{
    private static uint _sessionPid;
    private static readonly Dictionary<string, StableAddressLocateResult> Cache = new(StringComparer.Ordinal);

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

    private static string Key(ulong address, GmeValueType valueType) =>
        $"{address:X}:{valueType}";

    public static void Store(ulong address, GmeValueType valueType, StableAddressLocateResult result)
    {
        RefreshSession();
        if (result.Recommended == "none") return;
        Cache[Key(address, valueType)] = result;
    }

    public static bool TryGet(ulong address, GmeValueType valueType, out StableAddressLocateResult result)
    {
        RefreshSession();
        return Cache.TryGetValue(Key(address, valueType), out result!);
    }
}
