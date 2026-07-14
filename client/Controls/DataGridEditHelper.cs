using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using GameMemTool.Models;

namespace GameMemTool.Controls;

public static class DataGridEditHelper
{
    private static readonly HashSet<string> EditableColumns = new(StringComparer.Ordinal)
    {
        "描述", "备注", "类型"
    };

    public static void HandlePreviewMouseDoubleClick(
        DataGrid grid,
        MouseButtonEventArgs e,
        Action<ulong> openMemoryView,
        Action<IReadOnlyList<AddressListItem>>? onEditAddressListValue = null)
    {
        if (e.ChangedButton != MouseButton.Left) return;

        var cell = FindParent<DataGridCell>(e.OriginalSource as DependencyObject);
        if (cell?.Column == null) return;

        var header = cell.Column.Header?.ToString() ?? "";

        if (header == "锁定")
            return;

        if (header == "地址")
        {
            e.Handled = true;
            ulong addr = grid.SelectedItem switch
            {
                ScanResultItem sr => sr.Address,
                AddressListItem ai => ai.Address,
                _ => 0
            };
            if (addr != 0)
                openMemoryView(addr);
            return;
        }

        if (header == "数值" && onEditAddressListValue != null && cell.DataContext is AddressListItem clickedItem)
        {
            e.Handled = true;
            var selected = grid.SelectedItems.Cast<object>().OfType<AddressListItem>().ToList();
            var targets = selected.Count > 1 && selected.Contains(clickedItem)
                ? (IReadOnlyList<AddressListItem>)selected
                : [clickedItem];
            onEditAddressListValue(targets);
            return;
        }

        if (!EditableColumns.Contains(header) || cell.IsReadOnly || grid.IsReadOnly)
            return;

        e.Handled = true;
        grid.CurrentCell = new DataGridCellInfo(cell);
        if (!cell.IsEditing)
            grid.BeginEdit(e);
    }

    private static T? FindParent<T>(DependencyObject? child) where T : DependencyObject
    {
        while (child != null)
        {
            if (child is T found) return found;
            child = VisualTreeHelper.GetParent(child);
        }
        return null;
    }
}
