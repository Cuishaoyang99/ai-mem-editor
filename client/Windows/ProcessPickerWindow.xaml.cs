using System.Windows;
using System.Windows.Controls;
using GameMemTool.Services;

namespace GameMemTool.Windows;

public partial class ProcessPickerWindow : Window
{
    private List<ProcessEntry> _allEntries = [];

    public ProcessEntry? SelectedProcess { get; private set; }

    public ProcessPickerWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => RefreshList();
    }

    private void RefreshList()
    {
        _allEntries = ProcessEnumerator.Enumerate(ChkAppsOnly.IsChecked == true);
        ApplyFilter();
    }

    private void ApplyFilter()
    {
        var filtered = ProcessEnumerator.Filter(_allEntries, TxtFilter.Text).ToList();
        LvProcesses.ItemsSource = filtered;
        TxtCount.Text = $"共 {filtered.Count} 个进程";
        if (filtered.Count > 0 && LvProcesses.SelectedItem == null)
            LvProcesses.SelectedIndex = 0;
    }

    private void TxtFilter_TextChanged(object sender, TextChangedEventArgs e) => ApplyFilter();

    private void ChkAppsOnly_Changed(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        RefreshList();
    }

    private void BtnRefresh_Click(object sender, RoutedEventArgs e) => RefreshList();

    private void BtnOpen_Click(object sender, RoutedEventArgs e) => TryOpenAndClose();

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void LvProcesses_MouseDoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e) => TryOpenAndClose();

    private void TryOpenAndClose()
    {
        if (LvProcesses.SelectedItem is not ProcessEntry entry)
        {
            MessageBox.Show("请选择一个进程", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        SelectedProcess = entry;
        DialogResult = true;
        Close();
    }
}
