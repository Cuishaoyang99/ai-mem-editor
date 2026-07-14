using Microsoft.Win32;

namespace GameMemTool.Services;

public static class SystemProxyHelper
{
    /// <summary>Reads WinHTTP user proxy (may differ from IE proxy). Returns e.g. http://127.0.0.1:7890</summary>
    public static string? TryGetWinHttpProxy()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Internet Settings");
            if (key == null) return null;
            var enable = key.GetValue("ProxyEnable");
            if (enable is int en && en == 0) return null;
            var server = key.GetValue("ProxyServer") as string;
            if (string.IsNullOrWhiteSpace(server)) return null;
            if (server.Contains('='))
            {
                foreach (var part in server.Split(';', StringSplitOptions.RemoveEmptyEntries))
                {
                    var kv = part.Split('=', 2);
                    if (kv.Length == 2 && kv[0].Trim().Equals("http", StringComparison.OrdinalIgnoreCase))
                        return NormalizeProxyUrl(kv[1].Trim());
                }
                return null;
            }
            return NormalizeProxyUrl(server.Trim());
        }
        catch
        {
            return null;
        }
    }

    private static string NormalizeProxyUrl(string raw)
    {
        if (raw.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || raw.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            || raw.StartsWith("socks", StringComparison.OrdinalIgnoreCase))
            return raw;
        return "http://" + raw;
    }
}
