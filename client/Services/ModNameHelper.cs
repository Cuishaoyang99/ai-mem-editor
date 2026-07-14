using System.Text.RegularExpressions;

namespace GameMemTool.Services;

public static class ModNameHelper
{
    public const string UnnamedPlaceholder = "未命名修改项";

    private static readonly Regex HexAddressRegex = new(
        @"^(0x)?[0-9A-Fa-f]+$",
        RegexOptions.Compiled);

    public static bool LooksLikeAddress(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var t = text.Trim();
        if (t.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && t.Length > 2)
            return HexAddressRegex.IsMatch(t);
        return t.Length >= 6 && HexAddressRegex.IsMatch(t);
    }

    public static string GetDisplayLabel(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || LooksLikeAddress(name))
            return UnnamedPlaceholder;
        return name.Trim();
    }

    public static string NormalizeStoredName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || LooksLikeAddress(name))
            return "";
        return name.Trim();
    }
}
