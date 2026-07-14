using GameMemTool.Ai;
using GameMemTool.Models;
using GameMemTool.Native;

namespace GameMemTool.Services;

public readonly record struct AddressImportEntry(ulong Address, GmeValueType ValueType, string Description);

public static class AddressImportHelper
{
    private static readonly Dictionary<string, GmeValueType> TypeKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        ["byte"] = GmeValueType.Byte,
        ["int16"] = GmeValueType.Int16,
        ["2字节"] = GmeValueType.Int16,
        ["int32"] = GmeValueType.Int32,
        ["4字节"] = GmeValueType.Int32,
        ["int64"] = GmeValueType.Int64,
        ["8字节"] = GmeValueType.Int64,
        ["float"] = GmeValueType.Float,
        ["double"] = GmeValueType.Double,
    };

    public static IReadOnlyList<AddressImportEntry> ParseLines(string text, GmeValueType defaultType)
    {
        var results = new List<AddressImportEntry>();
        foreach (var line in text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var entry = TryParseLine(line.Trim(), defaultType);
            if (entry != null)
                results.Add(entry.Value);
        }
        return results;
    }

    public static AddressImportEntry? TryParseLine(string line, GmeValueType defaultType)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;

        var parts = line.Split([' ', '\t'], StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return null;

        if (!AiResponseParser.TryParseAddress(parts[0], out var addr))
            return null;

        var type = defaultType;
        var descStart = 1;
        if (parts.Length > 1 && TryParseTypeKeyword(parts[1], out var parsedType))
        {
            type = parsedType;
            descStart = 2;
        }

        var description = parts.Length > descStart
            ? string.Join(' ', parts, descStart, parts.Length - descStart)
            : "";

        return new AddressImportEntry(addr, type, description);
    }

    private static bool TryParseTypeKeyword(string token, out GmeValueType type) =>
        TypeKeywords.TryGetValue(token.Trim(), out type);

    public static int MergeIntoList(
        ICollection<AddressListItem> target,
        IEnumerable<AddressImportEntry> entries,
        Func<ulong, GmeValueType, string>? readValue = null)
    {
        var added = 0;
        foreach (var entry in entries)
        {
            if (target.Any(a => a.Address == entry.Address && a.ValueType == entry.ValueType))
                continue;

            var valueText = readValue?.Invoke(entry.Address, entry.ValueType) ?? "";
            target.Add(new AddressListItem
            {
                Address = entry.Address,
                ValueType = entry.ValueType,
                Description = entry.Description,
                ValueText = valueText
            });
            added++;
        }
        return added;
    }
}
