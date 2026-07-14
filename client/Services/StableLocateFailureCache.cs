using GameMemTool.Native;

namespace GameMemTool.Services;

/// <summary>记录 locate_stable_address 失败，防止同地址重复扫描。</summary>
public static class StableLocateFailureCache
{
    private static uint _sessionPid;
    private static readonly HashSet<string> FailedKeys = new(StringComparer.Ordinal);

    public static void Clear()
    {
        FailedKeys.Clear();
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
            FailedKeys.Clear();
            _sessionPid = pid;
        }
    }

    private static string Key(ulong address, GmeValueType valueType) =>
        $"{address:X}:{valueType}";

    public static void RecordFailure(ulong address, GmeValueType valueType)
    {
        RefreshSession();
        FailedKeys.Add(Key(address, valueType));
    }

    public static bool HasFailed(ulong address, GmeValueType valueType)
    {
        RefreshSession();
        return FailedKeys.Contains(Key(address, valueType));
    }

    public static void ClearFailure(ulong address, GmeValueType valueType)
    {
        RefreshSession();
        FailedKeys.Remove(Key(address, valueType));
    }
}
