using System.Windows;
using System.Windows.Input;
using GameMemTool.Services;

namespace GameMemTool.Windows;

public partial class HotkeyCaptureDialog : Window
{
    private bool _hasPendingCapture;
    private bool _cleared;

    public int CapturedModifiers { get; private set; }
    public int CapturedKey { get; private set; }

    public HotkeyCaptureDialog(string modName, int initialModifiers = 0, int initialKey = 0)
    {
        InitializeComponent();
        TxtContext.Text = $"为「{modName}」设置热键";
        CapturedModifiers = initialModifiers;
        CapturedKey = initialKey;
        _hasPendingCapture = initialKey > 0;
        UpdatePreview();
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        Focus();
        Keyboard.Focus(this);
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            ApplyClear();
            e.Handled = true;
            return;
        }

        if (HotkeyFormatHelper.IsModifierOnlyKey(e.Key))
        {
            TxtPreview.Text = "请先按完整组合键…";
            e.Handled = true;
            return;
        }

        if (!HotkeyFormatHelper.TryBuildFromKeyEvent(e, out var modifiers, out var vk))
            return;

        CapturedModifiers = modifiers;
        CapturedKey = vk;
        _cleared = false;
        _hasPendingCapture = true;
        UpdatePreview();
        BtnOk.IsEnabled = true;
        e.Handled = true;
    }

    private void UpdatePreview()
    {
        if (_cleared || CapturedKey <= 0)
        {
            TxtPreview.Text = "（无热键）";
            BtnOk.IsEnabled = _cleared;
            return;
        }

        TxtPreview.Text = HotkeyFormatHelper.FormatHotkey(CapturedModifiers, CapturedKey);
        BtnOk.IsEnabled = _hasPendingCapture;
    }

    private void ApplyClear()
    {
        CapturedModifiers = 0;
        CapturedKey = 0;
        _cleared = true;
        _hasPendingCapture = true;
        UpdatePreview();
    }

    private void BtnClear_Click(object sender, RoutedEventArgs e) => ApplyClear();

    private void BtnOk_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
