using System.Windows;
using System.Windows.Input;
using GameMemTool.Models;

namespace GameMemTool.Windows;

public partial class AddressValueEditDialog : Window
{
    public string NewValue { get; private set; } = "";

    public AddressValueEditDialog(IReadOnlyList<AddressListItem> items)
    {
        InitializeComponent();
        if (items.Count == 1)
        {
            var item = items[0];
            Title = "修改数值";
            TxtSummary.Text = $"{item.DescriptionOrAddress}  ·  {item.AddressHex}  ·  {item.TypeText}";
            TxtNewValue.Text = item.ValueText;
        }
        else
        {
            Title = $"批量修改数值（{items.Count} 项）";
            TxtSummary.Text = $"已选 {items.Count} 项；类型可能不同，将统一写入同一数值。";
            TxtNewValue.Text = items[0].ValueText;
        }
        Loaded += (_, _) =>
        {
            TxtNewValue.Focus();
            TxtNewValue.SelectAll();
        };
    }

    private void BtnOk_Click(object sender, RoutedEventArgs e) => TryConfirm();

    private void TxtNewValue_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            TryConfirm();
        }
    }

    private void TryConfirm()
    {
        NewValue = TxtNewValue.Text.Trim();
        if (string.IsNullOrEmpty(NewValue))
        {
            MessageBox.Show("请输入新数值。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        DialogResult = true;
        Close();
    }
}
