using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace GameMemTool.Services;

public static class CrashDumpService
{
    [Flags]
    private enum MiniDumpType : uint
    {
        MiniDumpNormal = 0x00000000,
        MiniDumpWithDataSegs = 0x00000001,
        MiniDumpWithFullMemory = 0x00000002
    }

    [DllImport("dbghelp.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool MiniDumpWriteDump(
        IntPtr hProcess,
        uint processId,
        SafeHandle hFile,
        MiniDumpType dumpType,
        IntPtr exceptionParam,
        IntPtr userStreamParam,
        IntPtr callbackParam);

    public static string? TryWriteCurrentProcessDump(Exception ex)
    {
        try
        {
            var dir = Path.Combine(GameDataStore.AppRoot, "dumps");
            Directory.CreateDirectory(dir);
            var path = Path.Combine(dir, $"GameMemTool-{DateTime.Now:yyyyMMdd-HHmmss}.dmp");
            using var fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
            var ok = MiniDumpWriteDump(
                Process.GetCurrentProcess().Handle,
                (uint)Environment.ProcessId,
                fs.SafeFileHandle,
                MiniDumpType.MiniDumpWithDataSegs,
                IntPtr.Zero,
                IntPtr.Zero,
                IntPtr.Zero);
            if (!ok) return null;
            FileLogger.LogError($"已写入崩溃转储: {path}", ex);
            return path;
        }
        catch
        {
            return null;
        }
    }
}
