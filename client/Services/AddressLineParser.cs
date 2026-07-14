using System.Text.RegularExpressions;
using GameMemTool.Ai;
using GameMemTool.Native;

namespace GameMemTool.Services;

public readonly record struct ParsedAddressEntry(
    ulong Address,
    GmeValueType ValueType,
    string ValueText,
    string Description);

public static class AddressLineParser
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

    public static IReadOnlyList<ParsedAddressEntry> ParseText(string text, GmeValueType defaultType = GmeValueType.Int32)
    {
        var results = new List<ParsedAddressEntry>();
        foreach (var line in text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            var entry = TryParseLine(line.Trim(), defaultType);
            if (entry != null)
                results.Add(entry.Value);
        }
        return results;
    }

    public static ParsedAddressEntry? TryParseLine(string line, GmeValueType defaultType = GmeValueType.Int32)
    {
        if (string.IsNullOrWhiteSpace(line)) return null;
        if (line.StartsWith('[') || line.Contains("Found 共") || line.Contains("地址列表共"))
            return null;

        if (line.Contains('|'))
            return TryParsePipeLine(line, defaultType);

        var import = AddressImportHelper.TryParseLine(line, defaultType);
        if (import == null) return null;
        return new ParsedAddressEntry(import.Value.Address, import.Value.ValueType, "", import.Value.Description);
    }

    private static ParsedAddressEntry? TryParsePipeLine(string line, GmeValueType defaultType)
    {
        var parts = line.Split('|', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return null;

        ulong? addr = null;
        GmeValueType type = defaultType;
        string? valueText = null;
        string? description = null;

        foreach (var part in parts)
        {
            if (AiResponseParser.TryParseAddress(part, out var parsedAddr))
            {
                addr = parsedAddr;
                continue;
            }

            if (TryParseTypeKeyword(part, out var parsedType))
            {
                type = parsedType;
                continue;
            }

            if (LooksLikeValue(part, type))
            {
                valueText ??= part;
                continue;
            }

            if (!string.IsNullOrWhiteSpace(part) && !part.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                description = string.IsNullOrWhiteSpace(description) ? part : description + " " + part;
        }

        if (addr == null) return null;

        if (parts.Length >= 2 && addr == null)
            return null;

        if (string.IsNullOrWhiteSpace(description))
        {
            var first = parts[0];
            if (!AiResponseParser.TryParseAddress(first, out _))
                description = first;
        }

        return new ParsedAddressEntry(addr.Value, type, valueText ?? "", description ?? "");
    }

    private static bool LooksLikeValue(string part, GmeValueType type)
    {
        if (AiResponseParser.TryParseAddress(part, out _)) return false;
        if (TryParseTypeKeyword(part, out _)) return false;
        if (part.Contains('+') || part.Contains(".exe", StringComparison.OrdinalIgnoreCase)) return false;
        return type switch
        {
            GmeValueType.Float or GmeValueType.Double =>
                Regex.IsMatch(part, @"^-?\d+(\.\d+)?([eE][+-]?\d+)?$"),
            _ => Regex.IsMatch(part, @"^-?\d+$") || Regex.IsMatch(part, @"^0x[0-9A-Fa-f]+$", RegexOptions.IgnoreCase)
        };
    }

    private static bool TryParseTypeKeyword(string token, out GmeValueType type) =>
        TypeKeywords.TryGetValue(token.Trim(), out type);
}
