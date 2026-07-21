using GameMemTool.Native;

namespace GameMemTool.Services;

public static class PointerLibraryService
{
    public static SavedPointerEntry SavePointer(
        string processName,
        GmePointerChain chain,
        int score,
        string purpose,
        string? notes = null)
    {
        var list = GameDataStore.LoadPointers(processName);
        var offsets = new List<string>();
        for (var i = 0; i < chain.OffsetCount && i < chain.Offsets.Length; i++)
            offsets.Add($"0x{chain.Offsets[i]:X}");

        var entry = new SavedPointerEntry
        {
            Module = chain.ModuleName ?? "",
            BaseOffset = chain.BaseOffset.ToString("X"),
            Offsets = offsets,
            Score = score,
            Purpose = purpose ?? "",
            Notes = notes ?? ""
        };
        list.Insert(0, entry);
        GameDataStore.SavePointers(processName, list);
        return entry;
    }

    public static SavedPointerEntry SaveFromChainInfo(
        string processName,
        PointerChainInfo info,
        int score,
        string purpose,
        string? notes = null) =>
        SavePointer(processName, info.Chain, score, purpose, notes);

    public static IReadOnlyList<SavedPointerEntry> ListPointers(string processName) =>
        GameDataStore.LoadPointers(processName);

    public static SavedPointerEntry? FindById(string processName, string id) =>
        GameDataStore.LoadPointers(processName).FirstOrDefault(p => p.Id == id);

    public static bool DeletePointer(string processName, string id)
    {
        var list = GameDataStore.LoadPointers(processName);
        var removed = list.RemoveAll(p => p.Id == id);
        if (removed == 0) return false;
        GameDataStore.SavePointers(processName, list);
        return true;
    }

    public static bool TryResolveSavedPointer(string processName, SavedPointerEntry entry, out ulong address)
    {
        address = 0;
        if (!GmeNative.GME_IsAttached()) return false;
        var offsets = new ulong[8];
        var count = Math.Min(entry.Offsets.Count, 8);
        for (var i = 0; i < count; i++)
        {
            var off = entry.Offsets[i].Trim();
            if (off.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) off = off[2..];
            if (!ulong.TryParse(off, System.Globalization.NumberStyles.HexNumber, null, out offsets[i]))
                return false;
        }
        var baseOff = entry.BaseOffset.Trim();
        if (baseOff.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) baseOff = baseOff[2..];
        if (!ulong.TryParse(baseOff, System.Globalization.NumberStyles.HexNumber, null, out var baseOffset))
            return false;

        var chain = new GmePointerChain
        {
            ModuleName = entry.Module,
            BaseOffset = baseOffset,
            OffsetCount = (uint)count,
            Offsets = offsets
        };
        return GmeNative.GME_ResolvePointerChain(ref chain, out address);
    }
}
