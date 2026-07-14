using System.ComponentModel;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using GameMemTool.Help;

namespace GameMemTool.Windows;

public partial class ModWorkflowPickerWindow : Window
{
    private readonly Action<string> _onStart;

    public ModWorkflowPickerWindow(Action<string> onStart)
    {
        _onStart = onStart;
        InitializeComponent();
        var view = CollectionViewSource.GetDefaultView(ModWorkflowCatalog.All);
        view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ModWorkflowItem.Category)));
        LstItems.ItemsSource = view;
        if (ModWorkflowCatalog.All.Count > 0)
            LstItems.SelectedIndex = 0;
    }

    private ModWorkflowItem? GetSelected() => LstItems.SelectedItem as ModWorkflowItem;

    private void LstItems_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (GetSelected() is not ModWorkflowItem item)
        {
            TxtTitle.Text = "";
            TxtIntro.Text = "";
            TxtUserSteps.Text = "";
            TxtAiSteps.Text = "";
            return;
        }

        TxtTitle.Text = item.Title;
        TxtIntro.Text = item.Intro;
        TxtUserSteps.Text = FormatSteps(item.UserSteps);
        TxtAiSteps.Text = FormatSteps(item.AiSteps);
    }

    private static string FormatSteps(string[] steps)
    {
        if (steps.Length == 0) return "";
        var sb = new StringBuilder();
        for (var i = 0; i < steps.Length; i++)
            sb.AppendLine($"{i + 1}. {steps[i]}");
        return sb.ToString().TrimEnd();
    }

    private void BtnStart_Click(object sender, RoutedEventArgs e)
    {
        var item = GetSelected();
        if (item == null)
        {
            MessageBox.Show("请先选择一项修改类型。", "修改向导", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        _onStart(item.Prompt);
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
