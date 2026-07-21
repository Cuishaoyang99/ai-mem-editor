using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using GameMemTool.Native;
using GameMemTool.Services;

namespace GameMemTool.Windows;

public partial class StructPanelWindow : Window
{
    private readonly string _processName;
    private readonly ObservableCollection<StructFieldRow> _rows = [];

    public StructPanelWindow(string processName, ulong? baseAddress = null)
    {
        _processName = processName;
        InitializeComponent();
        GridFields.ItemsSource = _rows;
        if (baseAddress.HasValue)
            TxtBaseAddr.Text = $"0x{baseAddress.Value:X}";
        ReloadTemplates();
    }

    public void SetBaseAddress(ulong addr) => TxtBaseAddr.Text = $"0x{addr:X}";

    private void ReloadTemplates()
    {
        var templates = GameDataStore.LoadStructTemplates(_processName);
        CmbTemplate.ItemsSource = templates;
        CmbTemplate.DisplayMemberPath = nameof(StructTemplate.Name);
        if (templates.Count > 0)
            CmbTemplate.SelectedIndex = 0;
    }

    private void CmbTemplate_SelectionChanged(object sender, SelectionChangedEventArgs e) => RefreshFields();

    private void BtnRefresh_Click(object sender, RoutedEventArgs e) => RefreshFields();

    private void RefreshFields()
    {
        _rows.Clear();
        if (CmbTemplate.SelectedItem is not StructTemplate template) return;
        if (!AddressParser.TryParse(TxtBaseAddr.Text, out var baseAddr))
        {
            MessageBox.Show("基址格式无效", "提示");
            return;
        }
        if (!GmeNative.GME_IsAttached())
        {
            MessageBox.Show("请先附加进程", "提示");
            return;
        }

        foreach (var field in template.Fields)
        {
            var type = ProfileResolveHelper.ParseValueType(field.Type);
            var size = (int)GmeNative.GME_GetValueTypeSize(type);
            if (!TryParseOffset(field.Offset, out var delta))
            {
                _rows.Add(new StructFieldRow(field.Name, field.Offset, field.Type, "偏移无效"));
                continue;
            }
            var addr = (ulong)((long)baseAddr + delta);
            var buf = new byte[size];
            if (!GmeNative.GME_ReadMemory(addr, buf, (uint)size))
                _rows.Add(new StructFieldRow(field.Name, field.Offset, field.Type, "读取失败"));
            else
                _rows.Add(new StructFieldRow(field.Name, field.Offset, field.Type, FormatValue(buf, type)));
        }
    }

    private static bool TryParseOffset(string text, out long delta)
    {
        delta = 0;
        text = text.Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
            return long.TryParse(text[2..], System.Globalization.NumberStyles.HexNumber, null, out delta);
        return long.TryParse(text, out delta);
    }

    private static string FormatValue(byte[] buf, GmeValueType type) => type switch
    {
        GmeValueType.Float => buf.Length >= 4 ? BitConverter.ToSingle(buf, 0).ToString("G9") : "?",
        GmeValueType.Double => buf.Length >= 8 ? BitConverter.ToDouble(buf, 0).ToString("G17") : "?",
        GmeValueType.Int64 => buf.Length >= 8 ? BitConverter.ToInt64(buf, 0).ToString() : "?",
        GmeValueType.Int16 => buf.Length >= 2 ? BitConverter.ToInt16(buf, 0).ToString() : "?",
        GmeValueType.Byte => buf.Length >= 1 ? buf[0].ToString() : "?",
        _ => buf.Length >= 4 ? BitConverter.ToInt32(buf, 0).ToString() : "?"
    };

    private sealed record StructFieldRow(string Name, string Offset, string Type, string Value);
}
