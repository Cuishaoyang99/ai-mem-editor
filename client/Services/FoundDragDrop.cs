using System.Text.Json;
using System.Windows;
using GameMemTool.Models;
using GameMemTool.Native;

namespace GameMemTool.Services;

public static class FoundDragDrop
{
    public const string FormatName = "GameMemTool.ScanResultItem";

    public static void StartDrag(UIElement source, ScanResultItem item)
    {
        var payload = JsonSerializer.Serialize(new FoundDragPayload
        {
            Address = item.Address,
            ValueType = item.Raw.ValueType.ToString(),
            ValueText = item.ValueText,
            Note = item.Note,
            TypeText = item.TypeText
        });
        var data = new DataObject(FormatName, payload);
        DragDrop.DoDragDrop(source, data, DragDropEffects.Copy);
    }

    public static bool TryGetPayload(IDataObject data, out ScanResultItem item)
    {
        item = null!;
        if (!data.GetDataPresent(FormatName)) return false;
        var json = data.GetData(FormatName) as string;
        if (string.IsNullOrWhiteSpace(json)) return false;
        try
        {
            var p = JsonSerializer.Deserialize<FoundDragPayload>(json);
            if (p == null) return false;
            var valueType = GmeValueType.Int32;
            if (!string.IsNullOrWhiteSpace(p.ValueType))
                Enum.TryParse(p.ValueType, out valueType);
            item = new ScanResultItem
            {
                Address = p.Address,
                AddressHex = $"0x{p.Address:X}",
                ValueText = p.ValueText ?? "",
                TypeText = p.TypeText ?? valueType.ToString(),
                Note = p.Note ?? "",
                Raw = new GmeScanResult { Address = p.Address, ValueType = valueType }
            };
            return true;
        }
        catch
        {
            return false;
        }
    }

    private sealed class FoundDragPayload
    {
        public ulong Address { get; set; }
        public string? ValueType { get; set; }
        public string? ValueText { get; set; }
        public string? Note { get; set; }
        public string? TypeText { get; set; }
    }
}
