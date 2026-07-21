using System.Text;
using GameMemTool.Native;

namespace GameMemTool.Services;

/// <summary>CE 风格文本指针链：一行 "module"+baseOffset, offset1, offset2</summary>
public static class PointerTextImportExport
{
    public static List<SavedPointerEntry> ImportFromText(string text, string purpose = "")
    {
        var list = new List<SavedPointerEntry>();
        foreach (var rawLine in text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line.StartsWith('#') || line.StartsWith("//")) continue;
            if (!TryParseLine(line, out var module, out var baseOffset, out var offsets)) continue;
            list.Add(new SavedPointerEntry
            {
                Module = module,
                BaseOffset = baseOffset,
                Offsets = offsets,
                Purpose = purpose
            });
        }
        return list;
    }

    public static string ExportToText(IEnumerable<SavedPointerEntry> pointers)
    {
        var sb = new StringBuilder();
        foreach (var p in pointers)
        {
            var mod = string.IsNullOrWhiteSpace(p.Module) ? "" : $"\"{p.Module}\"";
            sb.Append($"{mod}+0x{p.BaseOffset.TrimStart('0', 'x', 'X')}");
            foreach (var off in p.Offsets)
            {
                var o = off.Trim();
                if (!o.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                    o = "0x" + o;
                sb.Append($", {o}");
            }
            if (!string.IsNullOrWhiteSpace(p.Purpose))
                sb.Append($" // {p.Purpose}");
            sb.AppendLine();
        }
        return sb.ToString().TrimEnd();
    }

    public static int ImportAndMerge(string processName, string text, string purpose = "")
    {
        var incoming = ImportFromText(text, purpose);
        if (incoming.Count == 0) return 0;
        var existing = GameDataStore.LoadPointers(processName);
        existing.InsertRange(0, incoming);
        GameDataStore.SavePointers(processName, existing);
        return incoming.Count;
    }

    public static bool TryParseLine(string line, out string module, out string baseOffset, out List<string> offsets)
    {
        module = "";
        baseOffset = "0";
        offsets = [];
        var parts = line.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return false;

        var head = parts[0];
        var plus = head.LastIndexOf('+');
        if (plus < 0)
        {
            if (!TryParseHex(head, out var addrOnly)) return false;
            baseOffset = addrOnly;
            for (var i = 1; i < parts.Length; i++)
            {
                if (TryParseHex(parts[i], out var off))
                    offsets.Add(off);
            }
            return true;
        }

        module = head[..plus].Trim().Trim('"');
        var offPart = head[(plus + 1)..].Trim();
        if (!TryParseHex(offPart, out baseOffset)) return false;
        for (var i = 1; i < parts.Length; i++)
        {
            var seg = parts[i];
            var comment = seg.IndexOf("//", StringComparison.Ordinal);
            if (comment >= 0) seg = seg[..comment].Trim();
            if (TryParseHex(seg, out var off))
                offsets.Add(off);
        }
        return true;
    }

    public static SavedPointerEntry ToSavedEntry(string line, string purpose = "")
    {
        if (!TryParseLine(line, out var module, out var baseOffset, out var offsets))
            throw new FormatException($"无法解析指针链: {line}");
        return new SavedPointerEntry
        {
            Module = module,
            BaseOffset = baseOffset,
            Offsets = offsets,
            Purpose = purpose
        };
    }

    public static string FormatChainText(GmePointerChain chain)
    {
        var info = PointerChainInfo.From(chain);
        var entry = new SavedPointerEntry
        {
            Module = chain.ModuleName ?? "",
            BaseOffset = chain.BaseOffset.ToString("X"),
            Offsets = []
        };
        for (var i = 0; i < chain.OffsetCount && i < chain.Offsets.Length; i++)
            entry.Offsets.Add($"0x{chain.Offsets[i]:X}");
        return ExportToText([entry]).Split('\n')[0];
    }

    private static bool TryParseHex(string text, out string normalized)
    {
        normalized = "0";
        text = text.Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) text = text[2..];
        if (text.Length == 0) return false;
        if (!ulong.TryParse(text, System.Globalization.NumberStyles.HexNumber, null, out var val))
            return false;
        normalized = val.ToString("X");
        return true;
    }
}
