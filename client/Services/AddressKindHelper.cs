using System.Text;
using GameMemTool.Native;

namespace GameMemTool.Services;

/// <summary>判断地址属于模块映射还是堆/私有内存（影响 AOB 能否跨重启）。</summary>
public static class AddressKindHelper
{
    private const uint PageReadWrite = 0x04;
    private const uint PageExecuteReadWrite = 0x40;

    private static readonly HashSet<string> UnstableModuleNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "", "unknown", "heap"
    };

    /// <returns>heap | module | unknown</returns>
    public static string Classify(ulong address, out string? moduleHint, out uint protect)
    {
        moduleHint = null;
        protect = 0;

        var nameSb = new StringBuilder(260);
        if (!GmeNative.GME_QueryAddressInfo(address, nameSb, 260, out var moduleOffset, out protect))
            return "heap";

        moduleHint = nameSb.ToString().Trim();
        var fileName = ExtractFileName(moduleHint);

        if (string.IsNullOrWhiteSpace(fileName) || UnstableModuleNames.Contains(fileName))
            return "heap";

        if (moduleOffset > 0 &&
            (fileName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) ||
             fileName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)))
            return "module";

        var protLo = protect & 0xFF;
        if (protLo is PageReadWrite or PageExecuteReadWrite)
            return "heap";

        return "unknown";
    }

    public static bool IsHeapDataAddress(ulong address) =>
        Classify(address, out _, out _) == "heap";

    public static string? ExtractFileName(string? modulePath)
    {
        if (string.IsNullOrWhiteSpace(modulePath)) return null;
        var s = modulePath.Trim();
        var slash = s.LastIndexOfAny(['\\', '/']);
        if (slash >= 0 && slash < s.Length - 1)
            s = s[(slash + 1)..];
        return s;
    }
}
