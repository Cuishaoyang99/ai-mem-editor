using System.Windows;
using GameMemTool.Models;
using GameMemTool.Services;

namespace GameMemTool.Windows;

public partial class SaveToModDialog : Window
{
    private readonly AddressListItem _item;

    public SaveToModDialog(AddressListItem item, SavedGameProfile? profileHint = null, string? hint = null)
    {
        _item = item;
        InitializeComponent();
        CmbCategory.ItemsSource = SaveToModService.CollectCategories(profileHint);
        TxtHint.Text = hint ?? "填写功能说明即可保存；类型与持续生效将自动推断。";
        TxtName.Text = string.IsNullOrWhiteSpace(item.Description) ? "" : item.Description;
        TxtTargetValue.Text = item.ValueText;

        var inferredKind = SaveToModService.InferModKind(item);
        if (inferredKind == "toggle")
        {
            RbToggle.IsChecked = true;
            ChkContinuous.IsChecked = true;
        }
        else
        {
            RbValue.IsChecked = true;
            ChkContinuous.IsChecked = false;
        }

        var inferredCat = SaveToModService.InferCategory(TxtName.Text);
        if (!string.IsNullOrWhiteSpace(inferredCat))
            CmbCategory.Text = inferredCat;

        RbToggle.Checked += (_, _) => ChkContinuous.IsChecked = true;
        RbValue.Checked += (_, _) => ChkContinuous.IsChecked = false;
    }

    public SaveToModRequest? Result { get; private set; }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        var name = ModNameHelper.NormalizeStoredName(TxtName.Text);
        if (string.IsNullOrWhiteSpace(name))
        {
            MessageBox.Show("请填写功能说明（如：无限生命）。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var modKind = RbToggle.IsChecked == true ? "toggle" : "value";
        var continuous = ChkContinuous.IsChecked == true;
        if (modKind == "toggle" && !continuous)
            continuous = SaveToModService.DefaultContinuousForKind(modKind);

        Result = new SaveToModRequest
        {
            Name = name,
            Category = CmbCategory.Text?.Trim() ?? "",
            ModKind = modKind,
            TargetValue = TxtTargetValue.Text.Trim(),
            ContinuousApply = continuous,
            RunPointerScan = ChkPointer.IsChecked == true,
            SourceItem = _item
        };
        DialogResult = true;
        Close();
    }
}
