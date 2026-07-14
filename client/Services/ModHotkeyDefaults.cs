using GameMemTool.Models;

namespace GameMemTool.Services;

public static class ModHotkeyDefaults
{
    private static readonly int[] DefaultKeys =
    [
        0x61, 0x62, 0x63, 0x64, 0x65, 0x66, 0x67, 0x68, 0x69,
        0x60,
        0x70, 0x71, 0x72, 0x73, 0x74, 0x75, 0x76, 0x77, 0x78, 0x79, 0x7A, 0x7B
    ];

    public static bool EnsureDefaults(IList<GameModEntry> mods)
    {
        if (mods.Count == 0) return false;

        var used = CollectUsed(mods);
        var changed = false;
        foreach (var mod in mods)
        {
            if (mod.HotkeyKey > 0) continue;
            if (!TryTakeNext(used, out var key)) break;
            mod.HotkeyModifiers = 0;
            mod.HotkeyKey = key;
            used.Add((0, key));
            changed = true;
        }
        return changed;
    }

    public static (int Modifiers, int Key)? SuggestForNewMod(IReadOnlyList<GameModEntry> existing)
    {
        var used = CollectUsed(existing);
        return TryTakeNext(used, out var key) ? (0, key) : null;
    }

    public static void ApplyIfMissing(GameModEntry entry, IReadOnlyList<GameModEntry> existing)
    {
        if (entry.HotkeyKey > 0) return;
        var suggested = SuggestForNewMod(existing);
        if (!suggested.HasValue) return;
        entry.HotkeyModifiers = suggested.Value.Modifiers;
        entry.HotkeyKey = suggested.Value.Key;
    }

    private static HashSet<(int Modifiers, int Key)> CollectUsed(IEnumerable<GameModEntry> mods)
    {
        var used = new HashSet<(int, int)>();
        foreach (var mod in mods.Where(m => m.HotkeyKey > 0))
            used.Add((mod.HotkeyModifiers, mod.HotkeyKey));
        return used;
    }

    private static bool TryTakeNext(HashSet<(int Modifiers, int Key)> used, out int key)
    {
        foreach (var vk in DefaultKeys)
        {
            if (used.Contains((0, vk))) continue;
            key = vk;
            return true;
        }
        key = 0;
        return false;
    }
}
