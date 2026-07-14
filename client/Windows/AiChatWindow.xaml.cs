using System.Windows;
using GameMemTool.Controls;
using GameMemTool.Native;

namespace GameMemTool.Windows;

public partial class AiChatWindow : Window
{
    private readonly MainWindow _main;
    private bool _forceClose;

    public AiChatWindow(MainWindow main)
    {
        _main = main;
        InitializeComponent();
        ChatPanel.Initialize(main);
    }

    public void ShowAndFocus()
    {
        if (!IsVisible) Show();
        Activate();
        ChatPanel.FocusInput();
    }

    public void ForceClose()
    {
        _forceClose = true;
        Close();
    }

    public void StartWithAddressContext(ulong addr, GmeValueType type, string? description)
    {
        ShowAndFocus();
        ChatPanel.StartWithAddressContext(addr, type, description);
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_forceClose) return;
        Hide();
        e.Cancel = true;
    }
}
