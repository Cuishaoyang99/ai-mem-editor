using GameMemTool.Native;

namespace GameMemTool.Services;

public static class StackPointerFilter
{
    public static bool IsLikelyStackPointer(ulong address, GmeBpHitInfo? hit = null)
    {
        if (address == 0) return true;

        if (hit != null)
        {
            var rsp = hit.Value.Rsp;
            if (rsp != 0 && address >= rsp - 0x8000 && address <= rsp + 0x8000)
                return true;
        }

        var nameSb = new System.Text.StringBuilder(260);
        if (GmeNative.GME_QueryAddressInfo(address, nameSb, 260, out var modOff, out var protect))
        {
            var file = ModuleNameHelper.ExtractFileName(nameSb.ToString()) ?? "";
            if (!string.IsNullOrWhiteSpace(file) &&
                (file.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ||
                 file.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
                return false;
            if (modOff > 0) return false;
        }

        // x64 用户态栈/高地址临时区域
        if (address >= 0x0000000100000000ul && address < 0x00007FF000000000ul)
        {
            var kind = AddressKindHelper.Classify(address, out _, out _);
            if (kind == "heap" || kind == "unknown")
            {
                if (hit != null && address >= hit.Value.Rsp - 0x100000 && address <= hit.Value.Rsp + 0x100000)
                    return true;
            }
        }

        return false;
    }
}
