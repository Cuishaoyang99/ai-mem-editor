using GameMemTool.Models;
using GameMemTool.Native;

namespace GameMemTool.Services;

public static class AddressListWriteHelper
{
    public static bool TryApply(AddressListItem item, out string error)
    {
        error = "";
        if (!GmeNative.GME_IsAttached())
        {
            error = "未附加进程";
            return false;
        }

        byte[] bytes;
        try { bytes = GmeNative.ValueToBytes(item.ValueType, item.ValueText.Trim()); }
        catch
        {
            error = "数值格式无效";
            return false;
        }

        if (GmeNative.GME_WriteMemory(item.Address, bytes, (uint)bytes.Length))
            return true;

        error = GmeNative.GetLastError();
        return false;
    }
}
