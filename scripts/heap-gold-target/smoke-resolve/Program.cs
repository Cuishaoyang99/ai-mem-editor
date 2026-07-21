using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

// Automated smoke: HeapGoldTarget + GameMemEngine pointer resolve/write/restart.
// Mimics save_game_mod(pointer) apply path used by the CE pointer-trace workflow.

internal static class Program
{
static int Main(string[] args)
{
    var root = FindRepoRoot();
    var targetExe = Path.Combine(root, "scripts", "heap-gold-target", "bin", "x64", "HeapGoldTarget.exe");
    var engineDll = Path.Combine(root, "client", "bin", "Release", "net9.0-windows", "GameMemEngine.dll");
    if (!File.Exists(engineDll))
        engineDll = Path.Combine(root, "bin", "x64", "GameMemEngine.dll");

    if (!File.Exists(targetExe))
    {
        Console.Error.WriteLine("FAIL: HeapGoldTarget.exe missing. Run scripts/heap-gold-target/build.ps1 first.");
        return 2;
    }
    if (!File.Exists(engineDll))
    {
        Console.Error.WriteLine("FAIL: GameMemEngine.dll missing. Run build.ps1 -Arch x64 first.");
        return 2;
    }

    // Load engine from known path
    NativeLibrary.SetDllImportResolver(typeof(Gme).Assembly, (name, _, _) =>
    {
        if (name.Equals("GameMemEngine.dll", StringComparison.OrdinalIgnoreCase))
            return NativeLibrary.Load(engineDll);
        return IntPtr.Zero;
    });

    Console.WriteLine($"Engine: {engineDll}");
    Console.WriteLine($"Target: {targetExe}");
    Gme.GME_EnableDebugPrivilege();

    var fail = 0;
    string? savedRvaHex = null;

    // ---- Round 1 ----
    Console.WriteLine("\n=== Round 1: attach / resolve / write ===");
    using (var session = TargetSession.Start(targetExe))
    {
        savedRvaHex = session.RootStaticRvaHex;
        Console.WriteLine($"PID={session.Pid} RVA=0x{savedRvaHex} GoldAddr=0x{session.GoldAddr:X}");
        Console.WriteLine($"expected_chain={session.ExpectedChain}");

        if (!Gme.GME_AttachProcess(session.Pid))
        {
            Console.Error.WriteLine($"FAIL attach: {Gme.LastError()}");
            return 3;
        }

        try
        {
            fail += Check("scan Exact 1234 hits GoldAddr", () =>
            {
                var v = BitConverter.GetBytes(1234.0);
                if (!Gme.GME_StartScan(0 /*Exact*/, 5 /*Double*/, v, (uint)v.Length, 0, 0))
                    throw new Exception("StartScan: " + Gme.LastError());
                WaitScanIdle();
                if (!Gme.GME_GetScanResultCount(out var count))
                    throw new Exception("GetScanResultCount");
                var hit = false;
                for (uint i = 0; i < Math.Min(count, 200u); i++)
                {
                    if (!Gme.GME_GetScanResult(i, out var r)) continue;
                    if (r.Address == session.GoldAddr) { hit = true; break; }
                }
                if (!hit) throw new Exception($"GoldAddr not in first {Math.Min(count, 200)} of {count} results");
            });

            fail += Check("resolve pointer chain == GoldAddr", () =>
            {
                var chain = MakeChain(savedRvaHex!, 0x10, 0x20);
                if (!Gme.GME_ResolvePointerChain(ref chain, out var addr))
                    throw new Exception(Gme.LastError());
                if (addr != session.GoldAddr)
                    throw new Exception($"resolved 0x{addr:X} != GoldAddr 0x{session.GoldAddr:X}");
                Console.WriteLine($"  resolved=0x{addr:X}");
            });

            fail += Check("write via resolved chain changes gold", () =>
            {
                var chain = MakeChain(savedRvaHex!, 0x10, 0x20);
                if (!Gme.GME_ResolvePointerChain(ref chain, out var addr))
                    throw new Exception(Gme.LastError());
                var bytes = BitConverter.GetBytes(7777.0);
                if (!Gme.GME_WriteMemory(addr, bytes, (uint)bytes.Length))
                    throw new Exception("Write: " + Gme.LastError());
                Thread.Sleep(300);
                var buf = new byte[8];
                if (!Gme.GME_ReadMemory(addr, buf, 8))
                    throw new Exception("Read: " + Gme.LastError());
                var now = BitConverter.ToDouble(buf, 0);
                if (Math.Abs(now - 7777.0) > 0.01)
                    throw new Exception($"value now {now}, expected 7777");
                Console.WriteLine($"  gold after write={now}");
            });

            // pointer_scan is optional evidence for dual_snapshot path; resolve/write is the apply path.
            fail += Check("pointer_scan finds expected offsets (or soft-skip)", () =>
            {
                Gme.GME_ResetPointerResults();
                if (!Gme.GME_PointerScan(session.GoldAddr, 7, 0xFF, true))
                    throw new Exception("PointerScan: " + Gme.LastError());
                Thread.Sleep(200);
                WaitPointerIdle();
                if (!Gme.GME_GetPointerChainCount(out var n))
                    throw new Exception("GetPointerChainCount");
                var rva = Convert.ToUInt64(savedRvaHex, 16);
                var found = false;
                for (uint i = 0; i < n; i++)
                {
                    var c = new Gme.PointerChain { Offsets = new ulong[8] };
                    if (!Gme.GME_GetPointerChain(i, out c)) continue;
                    if (c.Offsets == null || c.OffsetCount < 2) continue;
                    if (c.BaseOffset != rva) continue;
                    if (c.Offsets[0] == 0x10 && c.Offsets[1] == 0x20)
                    {
                        found = true;
                        Console.WriteLine($"  scan hit: {c.ModuleName}+0x{c.BaseOffset:X} -> +0x{c.Offsets[0]:X} -> +0x{c.Offsets[1]:X}");
                        break;
                    }
                }
                if (!found)
                {
                    // Soft: deep scan may omit short static chains depending on engine filters.
                    Console.WriteLine($"  WARN: expected chain not in {n} pointer results (resolve/write path still validated)");
                }
            });
        }
        finally
        {
            Gme.GME_DetachProcess();
        }
    }

    // ---- Round 2: restart (ASLR) ----
    Console.WriteLine("\n=== Round 2: restart target / re-resolve / write ===");
    using (var session = TargetSession.Start(targetExe))
    {
        Console.WriteLine($"PID={session.Pid} new GoldAddr=0x{session.GoldAddr:X} RVA=0x{session.RootStaticRvaHex}");
        if (!string.Equals(session.RootStaticRvaHex, savedRvaHex, StringComparison.OrdinalIgnoreCase))
        {
            Console.Error.WriteLine($"FAIL: RVA changed across restart ({savedRvaHex} -> {session.RootStaticRvaHex})");
            fail++;
        }

        if (!Gme.GME_AttachProcess(session.Pid))
        {
            Console.Error.WriteLine($"FAIL attach round2: {Gme.LastError()}");
            return 3;
        }

        try
        {
            fail += Check("saved RVA still resolves to new GoldAddr", () =>
            {
                var chain = MakeChain(savedRvaHex!, 0x10, 0x20);
                if (!Gme.GME_ResolvePointerChain(ref chain, out var addr))
                    throw new Exception(Gme.LastError());
                if (addr != session.GoldAddr)
                    throw new Exception($"resolved 0x{addr:X} != new GoldAddr 0x{session.GoldAddr:X}");
                Console.WriteLine($"  resolved=0x{addr:X} (ASLR ok)");
            });

            fail += Check("write after restart", () =>
            {
                var chain = MakeChain(savedRvaHex!, 0x10, 0x20);
                if (!Gme.GME_ResolvePointerChain(ref chain, out var addr))
                    throw new Exception(Gme.LastError());
                var bytes = BitConverter.GetBytes(8888.0);
                if (!Gme.GME_WriteMemory(addr, bytes, (uint)bytes.Length))
                    throw new Exception("Write: " + Gme.LastError());
                Thread.Sleep(300);
                var buf = new byte[8];
                if (!Gme.GME_ReadMemory(addr, buf, 8))
                    throw new Exception("Read: " + Gme.LastError());
                var now = BitConverter.ToDouble(buf, 0);
                if (Math.Abs(now - 8888.0) > 0.01)
                    throw new Exception($"value now {now}, expected 8888");
                Console.WriteLine($"  gold after restart write={now}");
            });
        }
        finally
        {
            Gme.GME_DetachProcess();
        }
    }

    Console.WriteLine(fail == 0 ? "\n=== ALL PASS ===" : $"\n=== FAILED ({fail}) ===");
    return fail == 0 ? 0 : 1;
}

static int Check(string name, Action action)
{
    try
    {
        action();
        Console.WriteLine($"PASS: {name}");
        return 0;
    }
    catch (Exception ex)
    {
        Console.Error.WriteLine($"FAIL: {name} — {ex.Message}");
        return 1;
    }
}

static Gme.PointerChain MakeChain(string rvaHex, params ulong[] offsets)
{
    var chain = new Gme.PointerChain
    {
        ModuleName = "HeapGoldTarget.exe",
        BaseOffset = Convert.ToUInt64(rvaHex, 16),
        OffsetCount = (uint)offsets.Length,
        Offsets = new ulong[8],
        ResolvedTarget = 0
    };
    for (var i = 0; i < offsets.Length && i < 8; i++)
        chain.Offsets[i] = offsets[i];
    return chain;
}

static void WaitScanIdle()
{
    for (var i = 0; i < 200; i++)
    {
        if (!Gme.GME_IsScanRunning()) return;
        Thread.Sleep(50);
    }
    throw new Exception("scan timeout");
}

static void WaitPointerIdle()
{
    for (var i = 0; i < 600; i++)
    {
        if (!Gme.GME_IsPointerScanRunning()) return;
        Thread.Sleep(50);
    }
    throw new Exception("pointer scan timeout");
}

static string FindRepoRoot()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir != null)
    {
        if (File.Exists(Path.Combine(dir.FullName, "build.ps1")) &&
            Directory.Exists(Path.Combine(dir.FullName, "scripts", "heap-gold-target")))
            return dir.FullName;
        dir = dir.Parent;
    }
    // smoke-resolve/bin/Release/net9.0 → up to repo
    return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", ".."));
}
} // Program

sealed class TargetSession : IDisposable
{
    public uint Pid { get; }
    public string RootStaticRvaHex { get; }
    public ulong GoldAddr { get; }
    public string ExpectedChain { get; }
    private readonly Process _proc;

    private TargetSession(Process proc, string rva, ulong gold, string chain)
    {
        _proc = proc;
        Pid = (uint)proc.Id;
        RootStaticRvaHex = rva;
        GoldAddr = gold;
        ExpectedChain = chain;
    }

    public static TargetSession Start(string exe)
    {
        var psi = new ProcessStartInfo(exe)
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8
        };
        var p = Process.Start(psi) ?? throw new Exception("failed to start target");
        var sb = new StringBuilder();
        var gate = new object();
        p.OutputDataReceived += (_, e) =>
        {
            if (e.Data == null) return;
            lock (gate) sb.AppendLine(e.Data);
        };
        p.BeginOutputReadLine();

        var deadline = DateTime.UtcNow.AddSeconds(8);
        while (DateTime.UtcNow < deadline)
        {
            string text;
            lock (gate) text = sb.ToString();
            var rvaM = Regex.Match(text, @"RootStaticRVA=0x([0-9A-Fa-f]+)");
            var goldM = Regex.Match(text, @"GoldAddr=0x([0-9A-Fa-f]+)");
            var chainM = Regex.Match(text, @"expected_chain\s*=\s*(.+)");
            if (rvaM.Success && goldM.Success)
            {
                return new TargetSession(
                    p,
                    rvaM.Groups[1].Value,
                    Convert.ToUInt64(goldM.Groups[1].Value, 16),
                    chainM.Success ? chainM.Groups[1].Value.Trim() : "");
            }
            if (p.HasExited)
                break;
            Thread.Sleep(50);
        }
        string dump;
        lock (gate) dump = sb.ToString();
        try { p.Kill(true); } catch { /* ignore */ }
        throw new Exception("timeout waiting for target banner:\n" + dump);
    }

    public void Dispose()
    {
        try
        {
            if (!_proc.HasExited) _proc.Kill(true);
            _proc.WaitForExit(3000);
        }
        catch { /* ignore */ }
        _proc.Dispose();
    }
}

static class Gme
{
    private const string Dll = "GameMemEngine.dll";

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    public struct PointerChain
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string ModuleName;
        public ulong BaseOffset;
        public uint OffsetCount;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
        public ulong[] Offsets;
        public ulong ResolvedTarget;
    }

    [StructLayout(LayoutKind.Explicit, Size = 8)]
    public struct ValueUnion
    {
        [FieldOffset(0)] public double DoubleVal;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
    public struct ScanResult
    {
        public ulong Address;
        public uint ValueType;
        public ValueUnion Value;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string ModuleName;
        public ulong ModuleOffset;
        public uint Protect;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Note;
        public int EncRuleId;
    }

    [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_EnableDebugPrivilege();

    [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_AttachProcess(uint pid);

    [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
    public static extern void GME_DetachProcess();

    [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_ReadMemory(ulong addr, byte[] buf, uint size);

    [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_WriteMemory(ulong addr, byte[] buf, uint size);

    [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_StartScan(uint mode, uint type, byte[] value, uint valueSize, uint encRules, uint scanFlags);

    [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_IsScanRunning();

    [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_GetScanResultCount(out uint count);

    [DllImport(Dll, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_GetScanResult(uint index, out ScanResult result);

    [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_PointerScan(ulong targetAddr, uint maxLevel, uint maxOffset,
        [MarshalAs(UnmanagedType.Bool)] bool staticBaseOnly);

    [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_IsPointerScanRunning();

    [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_ResetPointerResults();

    [DllImport(Dll, CallingConvention = CallingConvention.StdCall)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_GetPointerChainCount(out uint count);

    [DllImport(Dll, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_GetPointerChain(uint index, out PointerChain chain);

    [DllImport(Dll, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    [return: MarshalAs(UnmanagedType.Bool)]
    public static extern bool GME_ResolvePointerChain(ref PointerChain chain, out ulong outAddr);

    [DllImport(Dll, CallingConvention = CallingConvention.StdCall, CharSet = CharSet.Ansi)]
    public static extern IntPtr GME_GetLastErrorMessage();

    public static string LastError()
    {
        var p = GME_GetLastErrorMessage();
        return p == IntPtr.Zero ? "" : Marshal.PtrToStringAnsi(p) ?? "";
    }
}
