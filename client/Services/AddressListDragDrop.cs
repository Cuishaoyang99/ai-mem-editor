using System.Text.Json;
using System.Windows;
using GameMemTool.Ai;
using GameMemTool.Models;

namespace GameMemTool.Services;

public static class AddressListDragDrop
{
    public const string FormatName = "GameMemTool.AddressListItem";

    public static void StartDrag(UIElement source, AddressListItem item)
    {
        var payload = JsonSerializer.Serialize(new AddressDragPayload
        {
            AddressHex = item.AddressHex
        });
        var data = new DataObject(FormatName, payload);
        DragDrop.DoDragDrop(source, data, DragDropEffects.Copy);
    }

    public static bool TryGetPayload(IDataObject data, out AddressListItem item)
    {
        item = null!;
        if (!data.GetDataPresent(FormatName)) return false;
        var json = data.GetData(FormatName) as string;
        if (string.IsNullOrWhiteSpace(json)) return false;
        try
        {
            var p = JsonSerializer.Deserialize<AddressDragPayload>(json);
            if (p == null || string.IsNullOrWhiteSpace(p.AddressHex)) return false;
            if (!AiResponseParser.TryParseAddress(p.AddressHex, out var addr)) return false;
            item = new AddressListItem { Address = addr };
            return true;
        }
        catch
        {
            return false;
        }
    }

    private sealed class AddressDragPayload
    {
        public string? AddressHex { get; set; }
    }
}
