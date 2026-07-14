namespace GameMemTool.Services;

public static class AddressParser
{
    public static bool TryParse(string text, out ulong addr)
    {
        addr = 0;
        text = text.Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            text = text[2..];
        return ulong.TryParse(text, System.Globalization.NumberStyles.HexNumber, null, out addr)
               || ulong.TryParse(text, out addr);
    }
}
