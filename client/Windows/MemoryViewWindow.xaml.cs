using System.Text;
using System.Windows;
using GameMemTool.Native;
using GameMemTool.Services;

namespace GameMemTool.Windows;

public record FoundWriteContext(ulong Address, GmeValueType ValueType);

public partial class MemoryViewWindow : Window
{
    private bool _forceClose;

    public Func<FoundWriteContext?>? GetFoundWriteContext { get; set; }
    public Func<string>? GetScanValueText { get; set; }

    public MemoryViewWindow()
    {
        InitializeComponent();
    }

    public void NavigateToAddress(ulong addr)
    {
        TxtMemAddr.Text = $"0x{addr:X}";
        RefreshHexView(addr);
    }

    public void ShowAndFocus()
    {
        if (!IsVisible)
            Show();
        Activate();
        Focus();
    }

    public void ForceClose()
    {
        _forceClose = true;
        Close();
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_forceClose) return;
        Hide();
        e.Cancel = true;
    }

    private void BtnMemGo_Click(object sender, RoutedEventArgs e)
    {
        if (!AddressParser.TryParse(TxtMemAddr.Text, out var addr))
        {
            MessageBox.Show("地址格式无效", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        RefreshHexView(addr);
    }

    private void BtnMemRefresh_Click(object sender, RoutedEventArgs e) => BtnMemGo_Click(sender, e);

    private void BtnWriteValue_Click(object sender, RoutedEventArgs e)
    {
        var ctx = GetFoundWriteContext?.Invoke();
        if (ctx == null)
        {
            MessageBox.Show("请先在主窗口 Found 列表中选择一行");
            return;
        }

        var valueText = GetScanValueText?.Invoke()?.Trim() ?? "";
        byte[] bytes;
        try { bytes = GmeNative.ValueToBytes(ctx.ValueType, valueText); }
        catch
        {
            MessageBox.Show("数值格式无效");
            return;
        }

        if (GmeNative.GME_WriteMemory(ctx.Address, bytes, (uint)bytes.Length))
            RefreshHexView(ctx.Address);
        else
            MessageBox.Show("写入失败: " + GmeNative.GetLastError(), "错误", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void RefreshHexView(ulong addr)
    {
        const int size = 256;
        var buf = new byte[size];
        if (!GmeNative.GME_ReadMemory(addr, buf, size))
        {
            TxtHexView.Text = "读取失败: " + GmeNative.GetLastError();
            return;
        }

        var sb = new StringBuilder();
        for (int row = 0; row < size; row += 16)
        {
            sb.Append($"{addr + (ulong)row:X8}  ");
            for (int col = 0; col < 16; col++)
                sb.Append($"{buf[row + col]:X2} ");
            sb.Append(" |");
            for (int col = 0; col < 16; col++)
            {
                byte b = buf[row + col];
                sb.Append(b >= 32 && b < 127 ? (char)b : '.');
            }
            sb.AppendLine("|");
        }
        TxtHexView.Text = sb.ToString();
    }
}
