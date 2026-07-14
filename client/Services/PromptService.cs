using System.Windows;

namespace GameMemTool.Services;

public static class PromptService
{
    public static string? Ask(string title, string prompt, string defaultValue = "")
    {
        var dlg = new Window
        {
            Title = title,
            Width = 360,
            Height = 140,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize
        };
        var panel = new System.Windows.Controls.StackPanel { Margin = new Thickness(12) };
        panel.Children.Add(new System.Windows.Controls.TextBlock { Text = prompt, Margin = new Thickness(0, 0, 0, 6) });
        var box = new System.Windows.Controls.TextBox { Text = defaultValue };
        panel.Children.Add(box);
        var buttons = new System.Windows.Controls.StackPanel
        {
            Orientation = System.Windows.Controls.Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 10, 0, 0)
        };
        string? result = null;
        var ok = new System.Windows.Controls.Button { Content = "确定", Width = 64, Margin = new Thickness(0, 0, 6, 0), IsDefault = true };
        ok.Click += (_, _) => { result = box.Text; dlg.DialogResult = true; dlg.Close(); };
        var cancel = new System.Windows.Controls.Button { Content = "取消", Width = 64, IsCancel = true };
        cancel.Click += (_, _) => { dlg.DialogResult = false; dlg.Close(); };
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        panel.Children.Add(buttons);
        dlg.Content = panel;
        if (Application.Current?.MainWindow != null && Application.Current.MainWindow.IsLoaded)
            dlg.Owner = Application.Current.MainWindow;
        return dlg.ShowDialog() == true ? result : null;
    }
}
