using GameMemTool.Native;

namespace GameMemTool.Services;

public static class ScanValueTypeInferrer
{
    public static GmeValueType Infer(
        string explicitType,
        string? value,
        string? userMessage,
        GmeValueType? lastScanType = null,
        bool isNextScan = false)
    {
        var explicitTrim = (explicitType ?? "").Trim();

        if (isNextScan && lastScanType.HasValue &&
            (string.IsNullOrEmpty(explicitTrim) ||
             explicitTrim.Equals("Int32", StringComparison.OrdinalIgnoreCase)))
        {
            return lastScanType.Value;
        }

        if (!string.IsNullOrEmpty(explicitTrim) &&
            !explicitTrim.Equals("Int32", StringComparison.OrdinalIgnoreCase))
            return ParseExplicit(explicitTrim);

        var fromMessage = InferFromUserMessage(userMessage, value);
        if (fromMessage.HasValue)
            return fromMessage.Value;

        if (!string.IsNullOrEmpty(explicitTrim))
            return ParseExplicit(explicitTrim);

        return lastScanType ?? GmeValueType.Int32;
    }

    private static GmeValueType? InferFromUserMessage(string? userMessage, string? value)
    {
        if (string.IsNullOrWhiteSpace(userMessage))
            return null;

        var msg = userMessage.ToLowerInvariant();

        if (ContainsAny(msg, "double", "双精度"))
            return GmeValueType.Double;
        if (ContainsAny(msg, "浮点", "float", "小数"))
            return GmeValueType.Float;
        if (ContainsAny(msg, "1字节", "单字节", "byte"))
            return GmeValueType.Byte;
        if (ContainsAny(msg, "2字节", "int16", "short"))
            return GmeValueType.Int16;
        if (ContainsAny(msg, "8字节", "int64", "long"))
            return GmeValueType.Int64;
        if (ContainsAny(msg, "4字节", "int32", "整数"))
            return GmeValueType.Int32;

        if (ContainsAny(msg, "浮点", "float", "小数") &&
            TryParseNumeric(value, out var n) && n >= 10000)
            return GmeValueType.Float;

        return null;
    }

    private static GmeValueType ParseExplicit(string text) => text.ToLowerInvariant() switch
    {
        "byte" => GmeValueType.Byte,
        "int16" => GmeValueType.Int16,
        "int64" => GmeValueType.Int64,
        "float" => GmeValueType.Float,
        "double" => GmeValueType.Double,
        "all" => GmeValueType.All,
        _ => GmeValueType.Int32
    };

    private static bool ContainsAny(string haystack, params string[] needles)
    {
        foreach (var n in needles)
        {
            if (haystack.Contains(n, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static bool TryParseNumeric(string? value, out double number)
    {
        number = 0;
        if (string.IsNullOrWhiteSpace(value)) return false;
        return double.TryParse(value.Trim(), out number);
    }
}
