using System.Windows;
using System.Windows.Input;
using GameMemTool.Services;

namespace GameMemTool.Windows;

public partial class HotkeySettingsWindow : Window
{
    private List<HotkeyRow> _rows = [];

    public HotkeySettingsWindow()
    {
        InitializeComponent();
        LoadRows();
    }

    public event Action? Saved;

    private void LoadRows()
    {
        _rows = HotkeySettingsStorage.Load()
            .Select(b => new HotkeyRow(b))
            .ToList();
        GridHotkeys.ItemsSource = _rows;
    }

    private void BtnReset_Click(object sender, RoutedEventArgs e)
    {
        _rows = HotkeySettingsStorage.GetDefaults().Select(b => new HotkeyRow(b)).ToList();
        GridHotkeys.ItemsSource = null;
        GridHotkeys.ItemsSource = _rows;
    }

    private void BtnSave_Click(object sender, RoutedEventArgs e)
    {
        HotkeySettingsStorage.Save(_rows.Select(r => r.Binding));
        Saved?.Invoke();
        DialogResult = true;
        Close();
    }

    private sealed class HotkeyRow
    {
        public HotkeyRow(HotkeyBinding binding) => Binding = binding;
        public HotkeyBinding Binding { get; }
        public string Label => Binding.Label;
        public string HotkeyText => FormatHotkey(Binding.Modifiers, Binding.Key);
    }

    private static string FormatHotkey(int modifiers, int key) =>
        HotkeyFormatHelper.FormatHotkey(modifiers, key);
}
