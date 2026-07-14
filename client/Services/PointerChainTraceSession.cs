using GameMemTool.Native;

namespace GameMemTool.Services;

public sealed class TraceLevelRecord
{
    public int Level { get; init; }
    public ulong WatchAddress { get; init; }
    public ulong FieldOffset { get; init; }
    public ulong ParentPointer { get; init; }
    public string Disasm { get; init; } = "";
    public string? RipModule { get; init; }
    public ulong RipOffset { get; init; }
}

public sealed class PointerChainDraft
{
    public string Module { get; set; } = "";
    public string BaseOffsetHex { get; set; } = "";
    public List<string> Offsets { get; } = [];
    public int TraceDepth { get; set; }
}

public static class PointerChainTraceSession
{
    private const int MaxDepth = 7;

    private static uint _sessionPid;
    private static ulong _heapTarget;
    private static ulong _currentWatch;
    private static GmeValueType _valueType;
    private static string _addressRole = "";
    private static string _processName = "";
    private static ulong? _confirmedReal;
    private static readonly List<TraceLevelRecord> _levels = [];
    private static PointerChainDraft? _chain;
    private static readonly HashSet<ulong> _visited = [];

    public static void Clear()
    {
        _sessionPid = 0;
        _heapTarget = 0;
        _currentWatch = 0;
        _valueType = GmeValueType.Int32;
        _addressRole = "";
        _processName = "";
        _confirmedReal = null;
        _levels.Clear();
        _chain = null;
        _visited.Clear();
    }

    public static void RefreshSession()
    {
        if (!GmeNative.GME_IsAttached()) { Clear(); return; }
        var pid = GmeNative.GME_GetAttachedPid();
        if (pid != _sessionPid) Clear();
    }

    public static void Init(ulong heapTarget, GmeValueType valueType, string addressRole, string processName, uint pid)
    {
        RefreshSession();
        _sessionPid = pid;
        _heapTarget = heapTarget;
        _currentWatch = heapTarget;
        _valueType = valueType;
        _addressRole = addressRole;
        _processName = processName;
        _confirmedReal = addressRole == "heap_dynamic" ? heapTarget : null;
        _levels.Clear();
        _chain = null;
        _visited.Clear();
    }

    public static bool TryGet(out ulong heapTarget, out ulong currentWatch, out GmeValueType valueType, out string addressRole)
    {
        RefreshSession();
        heapTarget = _heapTarget;
        currentWatch = _currentWatch;
        valueType = _valueType;
        addressRole = _addressRole;
        return _heapTarget != 0;
    }

    public static int LevelCount => _levels.Count;
    public static IReadOnlyList<TraceLevelRecord> Levels => _levels;
    public static PointerChainDraft? Chain => _chain;
    public static ulong? ConfirmedReal => _confirmedReal;
    public static int MaxTraceDepth => MaxDepth;

    public static void SetConfirmedReal(ulong addr)
    {
        RefreshSession();
        _confirmedReal = addr;
        _addressRole = "heap_dynamic";
        _currentWatch = addr;
        _heapTarget = addr;
    }

    public static void SetCurrentWatch(ulong addr) { RefreshSession(); _currentWatch = addr; }

    public static bool RecordLevel(TraceLevelRecord level, out string? error)
    {
        RefreshSession();
        error = null;
        if (_levels.Count >= MaxDepth)
        {
            error = "已达最大回溯 7 层";
            return false;
        }
        if (_visited.Contains(level.ParentPointer))
        {
            error = "检测到循环指针";
            return false;
        }
        _visited.Add(level.ParentPointer);
        _levels.Add(level);
        _currentWatch = level.ParentPointer;
        return true;
    }

    public static void SetChain(PointerChainDraft chain) { RefreshSession(); _chain = chain; }

    public static bool IsDisplayProxy => _addressRole == "display_proxy";
}
