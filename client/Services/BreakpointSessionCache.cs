using GameMemTool.Native;

namespace GameMemTool.Services;

/// <summary>保存最近一次断点命中与 code AOB，供 locate_code_aob / save_gold_mod_pack 使用。</summary>
public static class BreakpointSessionCache
{
    private static uint _sessionPid;
    private static GmeBpHitInfo? _lastHit;
    private static ulong _functionEntry;
    private static string? _codeAobPattern;
    private static string? _codeAobModule;

    public static void Clear()
    {
        _lastHit = null;
        _functionEntry = 0;
        _codeAobPattern = null;
        _codeAobModule = null;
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
            _lastHit = null;
            _functionEntry = 0;
            _codeAobPattern = null;
            _codeAobModule = null;
            _sessionPid = pid;
        }
    }

    public static void Store(GmeBpHitInfo hit)
    {
        RefreshSession();
        _lastHit = hit;
        _functionEntry = 0;
        _codeAobPattern = null;
        _codeAobModule = null;
    }

    public static void StoreCodeAob(ulong functionEntry, string pattern, string? module)
    {
        RefreshSession();
        _functionEntry = functionEntry;
        _codeAobPattern = pattern;
        _codeAobModule = module;
    }

    public static bool TryGetLastHit(out GmeBpHitInfo hit)
    {
        RefreshSession();
        if (_lastHit == null)
        {
            hit = default;
            return false;
        }
        hit = _lastHit.Value;
        return true;
    }

    public static bool IsBreakpointOnAddress(ulong dataAddress)
    {
        RefreshSession();
        return _lastHit != null && _lastHit.Value.Address == dataAddress;
    }

    public static bool TryGetCodeAob(out string pattern, out ulong functionEntry, out string? module)
    {
        RefreshSession();
        if (string.IsNullOrWhiteSpace(_codeAobPattern))
        {
            pattern = "";
            functionEntry = 0;
            module = null;
            return false;
        }
        pattern = _codeAobPattern!;
        functionEntry = _functionEntry;
        module = _codeAobModule;
        return true;
    }
}
