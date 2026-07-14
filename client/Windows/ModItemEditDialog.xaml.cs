using System.Windows;
using GameMemTool.Models;
using GameMemTool.Services;

namespace GameMemTool.Windows;

public partial class ModItemEditDialog : Window
{
    public ModItemEditDialog(ModDisplayItem mod, IReadOnlyList<string>? categories = null)
    {
        InitializeComponent();
        Mod = mod;
        CmbCategory.ItemsSource = categories ?? SaveToModService.CollectCategories(null);
        TxtName.Text = mod.Name;
        CmbCategory.Text = mod.Category;
        if (mod.IsValueMod)
            RbValue.IsChecked = true;
        else
            RbToggle.IsChecked = true;
        ChkContinuous.IsChecked = mod.ContinuousApply;
        RbToggle.Checked += (_, _) =>
        {
            ChkContinuous.IsChecked = true;
            ExpAdvanced.IsExpanded = false;
        };
        RbValue.Checked += (_, _) =>
        {
            ExpAdvanced.IsExpanded = true;
            if (ChkContinuous.IsChecked != true)
                ChkContinuous.IsChecked = false;
        };
        if (mod.IsValueMod)
            ExpAdvanced.IsExpanded = mod.ContinuousApply;
    }

    public ModDisplayItem Mod { get; }
    public bool Deleted { get; private set; }

    private void BtnOk_Click(object sender, RoutedEventArgs e)
    {
        var name = ModNameHelper.NormalizeStoredName(TxtName.Text);
        if (string.IsNullOrWhiteSpace(name))
        {
            MessageBox.Show("请填写功能说明。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        Mod.Name = name;
        Mod.Category = CmbCategory.Text?.Trim() ?? "";
        Mod.ModKind = RbToggle.IsChecked == true ? "toggle" : "value";
        Mod.ContinuousApply = ChkContinuous.IsChecked == true;
        DialogResult = true;
        Close();
    }

    private void BtnDelete_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show($"删除「{Mod.DisplayLabel}」？", "确认", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        Deleted = true;
        DialogResult = true;
        Close();
    }
}
