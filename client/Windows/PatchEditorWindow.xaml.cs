using System.Globalization;
using System.Windows;
using GameMemTool.Native;
using GameMemTool.Services;

namespace GameMemTool.Windows;

public partial class PatchEditorWindow : Window
{
    public PatchEditorWindow(ulong? initialAddress = null)
    {
        InitializeComponent();
        if (initialAddress.HasValue)
            TxtAddress.Text = $"0x{initialAddress.Value:X}";
    }

    private void BtnWritePatch_Click(object sender, RoutedEventArgs e)
    {
        if (!GmeNative.GME_IsAttached())
        {
            MessageBox.Show("请先附加进程", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (!AddressParser.TryParse(TxtAddress.Text, out var addr))
        {
            MessageBox.Show("地址格式无效", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (!TryParseHexBytes(TxtReplaceBytes.Text, out var replaceBytes, allowWildcard: false))
        {
            MessageBox.Show("替换字节格式无效（示例: 90 90 90 或 B8 01 00 00 00）", "提示");
            return;
        }
        if (replaceBytes.Length == 0)
        {
            MessageBox.Show("替换字节不能为空", "提示");
            return;
        }

        if (TryParseHexBytes(TxtSearchPattern.Text, out var searchBytes, allowWildcard: true) && searchBytes.Length > 0)
        {
            var buf = new byte[Math.Max(searchBytes.Length, replaceBytes.Length + 256)];
            if (!GmeNative.GME_ReadMemory(addr, buf, (uint)buf.Length))
            {
                MessageBox.Show("读取内存失败: " + GmeNative.GetLastError(), "错误", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }
            var matchAt = FindPattern(buf, searchBytes);
            if (matchAt < 0)
            {
                MessageBox.Show("未在目标地址附近匹配搜索模式", "提示");
                return;
            }
            addr += (ulong)matchAt;
        }

        if (GmeNative.GME_WriteMemory(addr, replaceBytes, (uint)replaceBytes.Length))
            MessageBox.Show($"已写入 {replaceBytes.Length} 字节 @ 0x{addr:X}", "成功");
        else
            MessageBox.Show("写入失败: " + GmeNative.GetLastError(), "错误", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private static bool TryParseHexBytes(string text, out byte[] bytes, bool allowWildcard)
    {
        bytes = [];
        var parts = text.Split([' ', '\t', '\r', '\n', ','], StringSplitOptions.RemoveEmptyEntries);
        var list = new List<byte>();
        foreach (var part in parts)
        {
            var p = part.Trim();
            if (allowWildcard && (p == "??" || p == "?"))
                continue;
            if (p.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) p = p[2..];
            if (p.Length == 0) continue;
            if (!byte.TryParse(p, NumberStyles.HexNumber, null, out var b))
                return false;
            list.Add(b);
        }
        bytes = list.ToArray();
        return true;
    }

    private static int FindPattern(byte[] haystack, byte[] needle)
    {
        if (needle.Length == 0 || haystack.Length < needle.Length) return -1;
        for (var i = 0; i <= haystack.Length - needle.Length; i++)
        {
            var ok = true;
            for (var j = 0; j < needle.Length; j++)
            {
                if (haystack[i + j] != needle[j]) { ok = false; break; }
            }
            if (ok) return i;
        }
        return -1;
    }
}
