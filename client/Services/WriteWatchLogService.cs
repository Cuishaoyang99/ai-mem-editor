using GameMemTool.Native;

namespace GameMemTool.Services;

public static class WriteWatchLogService
{
    public static void LogBreakpointHit(string? processName, GmeBpHitInfo info)
    {
        if (string.IsNullOrWhiteSpace(processName)) return;
        var disasm = info.GetDisasmLines().FirstOrDefault() ?? "";
        var line = $"slot={info.Slot} watch=0x{info.Address:X} RIP=0x{info.Rip:X} " +
                   $"RAX=0x{info.Rax:X} RCX=0x{info.Rcx:X} RDX=0x{info.Rdx:X} {disasm}";
        GameDataStore.AppendWriteWatchLog(processName, line);
    }
}
