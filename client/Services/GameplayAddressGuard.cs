using GameMemTool.Ai;
using GameMemTool.Models;

namespace GameMemTool.Services;

public static class GameplayAddressGuard
{
    public static bool IsKnownDataAddress(MainWindow main, ulong addr)
    {
        foreach (var item in main.GetAddressListItems())
        {
            if (item.Address == addr) return true;
        }
        foreach (var item in main.GetFoundResults())
        {
            if (item.Address == addr) return true;
        }
        return false;
    }

    public static bool IsHookMultiplyOnDataAddress(MainWindow main, GameModEntry mod, out ulong dataAddr)
    {
        dataAddr = 0;
        if (!mod.IsHookMultiplyMod) return false;

        if (string.Equals(mod.ResolveType, "static", StringComparison.OrdinalIgnoreCase) &&
            !string.IsNullOrWhiteSpace(mod.StaticAddress) &&
            AiResponseParser.TryParseAddress(mod.StaticAddress, out dataAddr))
        {
            return IsKnownDataAddress(main, dataAddr);
        }

        if (ProfileResolveHelper.TryResolveAddress(mod, out dataAddr, out _) &&
            IsKnownDataAddress(main, dataAddr))
            return true;

        dataAddr = 0;
        return false;
    }
}
