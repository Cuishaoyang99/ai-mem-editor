using System.Runtime.InteropServices;

namespace GameMemTool.Native;

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)]
public struct GmeBpHitInfo
{
    public ulong Address;
    public GmeBpAccess Access;
    public uint Slot;
    public ulong Rax, Rbx, Rcx, Rdx, Rsi, Rdi, Rsp, Rbp;
    public ulong Rip, R8, R9, R10, R11, R12, R13, R14, R15;

    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 40 * 256)]
    public byte[] DisasmFlat;

    public int DisasmLineCount;

    [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32 * 512)]
    public byte[] StackFlat;

    public int StackFrameCount;

    public GmeBpHitInfo()
    {
        DisasmFlat = new byte[40 * 256];
        StackFlat = new byte[32 * 512];
    }

    public string[] GetDisasmLines()
    {
        var lines = new List<string>();
        if (DisasmFlat == null) return Array.Empty<string>();
        for (int i = 0; i < DisasmLineCount && i < 40; i++)
        {
            int offset = i * 256;
            int len = 0;
            while (len < 256 && DisasmFlat[offset + len] != 0) len++;
            lines.Add(System.Text.Encoding.ASCII.GetString(DisasmFlat, offset, len));
        }
        return lines.ToArray();
    }

    public string[] GetStackLines()
    {
        var lines = new List<string>();
        if (StackFlat == null) return Array.Empty<string>();
        for (int i = 0; i < StackFrameCount && i < 32; i++)
        {
            int offset = i * 512;
            int len = 0;
            while (len < 512 && StackFlat[offset + len] != 0) len++;
            lines.Add(System.Text.Encoding.ASCII.GetString(StackFlat, offset, len));
        }
        return lines.ToArray();
    }
}
