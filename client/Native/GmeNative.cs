using System.Runtime.InteropServices;
using System.Text;
using System.IO;
using GameMemTool.Services;

namespace GameMemTool.Native;

public enum GmeValueType : uint
{
    Byte = 0,
    Int16 = 1,
    Int32 = 2,
    Int64 = 3,
    Float = 4,
    Double = 5,
    All = 6,
    Utf8 = 7,
    Utf16 = 8
}

public enum GmeScanMode : uint
{
    Exact = 0,
    Fuzzy = 1,
    Encrypted = 2,
    Snapshot = 3
}

[Flags]
public enum GmeScanFlags : uint
{
    None = 0,
    Truncated = 0x00000001,
    ExcludeSystemModules = 0x00000002,
    Writable = 0x00000004,
    Private = 0x00000008,
    Image = 0x00000010,
    CompareGreater = 0x00000020,
    CompareLess = 0x00000040
}

public enum GmeFuzzyFilter : uint
{
    Unknown = 0,
    Changed = 1,
    Unchanged = 2,
    Increased = 3,
    Decreased = 4,
    All = 5
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
public struct GmeModuleInfo
{
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
    public string Name;
    public ulong Base;
    public ulong Size;
    [MarshalAs(UnmanagedType.Bool)]
    public bool IsSystem;
}

public enum GmeBpAccess : uint
{
    Read = 0,
    Write = 1,
    ReadWrite = 2
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
public struct GmeProcessInfo
{
    public uint Pid;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
    public string Name;
    [MarshalAs(UnmanagedType.Bool)]
    public bool Is64Bit;
}

[StructLayout(LayoutKind.Explicit)]
public struct GmeValueUnion
{
    [FieldOffset(0)] public byte ByteVal;
    [FieldOffset(0)] public short Int16Val;
    [FieldOffset(0)] public int Int32Val;
    [FieldOffset(0)] public long Int64Val;
    [FieldOffset(0)] public float FloatVal;
    [FieldOffset(0)] public double DoubleVal;
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
public struct GmeScanResult
{
    public ulong Address;
    public GmeValueType ValueType;
    public GmeValueUnion Value;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
    public string ModuleName;
    public ulong ModuleOffset;
    public uint Protect;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
    public string Note;
    public int EncRuleId;
}

public static class GmeNative
{
    private const string DllName = "GameMemEngine.dll";

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    public static extern IntPtr GME_GetLastErrorMessage();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    public static extern uint GME_GetValueTypeSize(GmeValueType type);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_EnableDebugPrivilege();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_AttachProcess(uint pid);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    public static extern void GME_DetachProcess();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    public static extern void GME_DetachProcessFast();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_IsAttached();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    public static extern uint GME_GetAttachedPid();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_EnumProcesses([Out] GmeProcessInfo[] buffer, uint capacity, out uint outCount);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_SuspendProcess();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_ResumeProcess();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_IsProcessSuspended();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_ReadMemory(ulong addr, byte[] buf, uint size);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_WriteMemory(ulong addr, byte[] buf, uint size);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_QueryModuleInfo(ulong addr, StringBuilder moduleName, uint nameSize, out ulong moduleOffset);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_QueryAddressInfo(ulong addr, StringBuilder moduleName, uint nameSize, out ulong moduleOffset, out uint protect);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_EnumModules([Out] GmeModuleInfo[] buffer, uint capacity, out uint outCount);

    public static string FormatProtect(uint protect) => protect switch
    {
        0x01 => "NOACCESS",
        0x02 => "READONLY",
        0x04 => "READWRITE",
        0x08 => "WRITECOPY",
        0x10 => "EXECUTE",
        0x20 => "EXECUTE_READ",
        0x40 => "EXECUTE_READWRITE",
        0x80 => "EXECUTE_WRITECOPY",
        _ => $"0x{protect:X}"
    };

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_StartScan(GmeScanMode mode, GmeValueType type, byte[] value, uint valueSize, uint encRules, uint scanFlags);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_NextScan(GmeFuzzyFilter filter);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_NextScanEx(GmeFuzzyFilter filter, GmeValueType type, byte[] value, uint valueSize, uint scanFlags);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_GetLastScanMode(out GmeScanMode mode);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_RestoreFuzzyBaseline();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_CancelScan();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_IsScanRunning();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_GetScanProgress(out float progress);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_GetScanResultCount(out uint count);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_GetScanResult(uint index, out GmeScanResult result);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_ResetScanResults();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    public static extern void GME_SetScanResultLimit(uint limit);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    public static extern uint GME_GetScanResultLimit();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_UndoScan();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_CanUndoScan();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_SnapshotTake();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_SnapshotDiff(GmeValueType type);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_HasSnapshot();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_IsSnapshotRunning();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_GetSnapshotProgress(out float progress);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_StartDebugSession();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_StopDebugSession();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_IsDebugSessionActive();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_SetHwBreakpoint(ulong addr, GmeBpAccess access, uint slot);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_SetHwBreakpointEx(ulong addr, GmeBpAccess access, uint slot, uint sizeBytes, bool oneShot);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_RemoveHwBreakpoint(uint slot);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_RemoveAllHwBreakpoints();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_WaitBreakpoint(out GmeBpHitInfo info, uint timeoutMs);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_InjectHookDll(string hookDllPath);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_UninjectHookDll();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_IsHookDllInjected();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_GdiTraceStart(int x, int y, int w, int h);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_GdiTraceStop();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_GdiTracePoll([Out] GmeGdiTextEvent[] buffer, uint capacity, out uint outCount);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_GdiTraceClear();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_GdiTraceSetFilter(string? filterTextOrNull);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_HookSetMultiply(ulong addr, GmeValueType type, float multiplier);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_HookSetFreeze(ulong addr, byte[] value, uint valueSize);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_HookSetIntercept(ulong funcAddr, float multiplier);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_HookSetInterceptFloat(ulong funcAddr, float multiplier);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_ContinueDebug();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_HookRemove(ulong addr);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_HookRemoveAll();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_AobScan(string pattern, string? moduleNameOrNull);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_CancelAobScan();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_IsAobScanRunning();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_GetAobScanProgress(out float progress);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_GetAobResultCount(out uint count);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_GetAobResult(uint index, out GmeAobResult result);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_ResetAobResults();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_PointerScan(ulong targetAddr, uint maxLevel, uint maxOffset,
        [MarshalAs(UnmanagedType.Bool)] bool staticBaseOnly);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_CancelPointerScan();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_IsPointerScanRunning();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_GetPointerScanProgress(out float progress);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_GetPointerChainCount(out uint count);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_GetPointerChain(uint index, out GmePointerChain chain);

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_ResetPointerResults();

    [DllImport(DllName, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_ResolvePointerChain(ref GmePointerChain chain, out ulong outAddr);

    public static string ResolveHookDllPath()
    {
        var baseDir = AppDomain.CurrentDomain.BaseDirectory;
        var path = Path.Combine(baseDir, "GameMemHook.dll");
        if (File.Exists(path))
        {
            DllPeHelper.ValidateForCurrentProcess(path, "GameMemHook.dll");
            return path;
        }
        var arch = Environment.Is64BitProcess ? "x64" : "x86";
        var alt = Path.GetFullPath(Path.Combine(baseDir, "..", "..", "..", "..", "bin", arch, "GameMemHook.dll"));
        if (File.Exists(alt))
        {
            DllPeHelper.ValidateForCurrentProcess(alt, "GameMemHook.dll");
            return alt;
        }
        return path;
    }

    public static string GetLastError()
    {
        var ptr = GME_GetLastErrorMessage();
        return ptr == IntPtr.Zero ? string.Empty : Marshal.PtrToStringAnsi(ptr) ?? string.Empty;
    }

    public static byte[] ValueToBytes(GmeValueType type, string text)
    {
        return type switch
        {
            GmeValueType.Byte => new[] { byte.Parse(text) },
            GmeValueType.Int16 => BitConverter.GetBytes(short.Parse(text)),
            GmeValueType.Int32 => BitConverter.GetBytes(int.Parse(text)),
            GmeValueType.Int64 => BitConverter.GetBytes(long.Parse(text)),
            GmeValueType.Float => BitConverter.GetBytes(float.Parse(text)),
            GmeValueType.Double => BitConverter.GetBytes(double.Parse(text)),
            GmeValueType.All => BitConverter.GetBytes(int.Parse(text)),
            GmeValueType.Utf8 => Encoding.UTF8.GetBytes(text),
            GmeValueType.Utf16 => Encoding.Unicode.GetBytes(text),
            _ => BitConverter.GetBytes(int.Parse(text))
        };
    }

    public static uint GetScanFlags(GmeValueType type, string text)
    {
        if (type is not (GmeValueType.Float or GmeValueType.Double))
            return (uint)GmeScanFlags.None;
        var t = text.Trim();
        if (t.Contains('.') || t.Contains('e', StringComparison.OrdinalIgnoreCase))
            return (uint)GmeScanFlags.None;
        return (uint)GmeScanFlags.Truncated;
    }

    public static string FormatValue(GmeScanResult r)
    {
        return r.ValueType switch
        {
            GmeValueType.Byte => r.Value.ByteVal.ToString(),
            GmeValueType.Int16 => r.Value.Int16Val.ToString(),
            GmeValueType.Int32 => r.Value.Int32Val.ToString(),
            GmeValueType.Int64 => r.Value.Int64Val.ToString(),
            GmeValueType.Float => r.Value.FloatVal.ToString("G"),
            GmeValueType.Double => r.Value.DoubleVal.ToString("G"),
            GmeValueType.Utf8 or GmeValueType.Utf16 =>
                string.IsNullOrWhiteSpace(r.Note) ? "(string)" : r.Note,
            _ => "?"
        };
    }

    public static string FormatValueType(GmeValueType type) => type switch
    {
        GmeValueType.Utf8 => "UTF-8",
        GmeValueType.Utf16 => "UTF-16",
        GmeValueType.All => "全部",
        _ => type.ToString()
    };
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
public struct GmeGdiTextEvent
{
    public uint Tick;
    public int X;
    public int Y;
    public ulong Rip;
    public uint StackDepth;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
    public ulong[] StackFrames;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
    public string Text;
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
public struct GmeAobResult
{
    public ulong Address;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
    public string ModuleName;
    public ulong ModuleOffset;
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
public struct GmePointerChain
{
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
    public string ModuleName;
    public ulong BaseOffset;
    public uint OffsetCount;
    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
    public ulong[] Offsets;
    public ulong ResolvedTarget;
}
