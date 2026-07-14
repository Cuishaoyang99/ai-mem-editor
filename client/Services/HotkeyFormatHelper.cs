using System.Windows.Input;

namespace GameMemTool.Services;

public static class HotkeyFormatHelper
{
    public const int ModAlt = 0x0001;
    public const int ModControl = 0x0002;
    public const int ModShift = 0x0004;
    public const int ModWin = 0x0008;

    public static string FormatHotkey(int modifiers, int key)
    {
        if (key <= 0) return "";
        var parts = new List<string>();
        if ((modifiers & ModAlt) != 0) parts.Add("Alt");
        if ((modifiers & ModControl) != 0) parts.Add("Ctrl");
        if ((modifiers & ModShift) != 0) parts.Add("Shift");
        if ((modifiers & ModWin) != 0) parts.Add("Win");
        parts.Add(FormatKeyName(key));
        return string.Join("+", parts);
    }

    public static string FormatKeyName(int vk)
    {
        var key = KeyInterop.KeyFromVirtualKey(vk);
        return key switch
        {
            Key.NumPad0 => "小键盘0",
            Key.NumPad1 => "小键盘1",
            Key.NumPad2 => "小键盘2",
            Key.NumPad3 => "小键盘3",
            Key.NumPad4 => "小键盘4",
            Key.NumPad5 => "小键盘5",
            Key.NumPad6 => "小键盘6",
            Key.NumPad7 => "小键盘7",
            Key.NumPad8 => "小键盘8",
            Key.NumPad9 => "小键盘9",
            Key.D0 => "0",
            Key.D1 => "1",
            Key.D2 => "2",
            Key.D3 => "3",
            Key.D4 => "4",
            Key.D5 => "5",
            Key.D6 => "6",
            Key.D7 => "7",
            Key.D8 => "8",
            Key.D9 => "9",
            Key.OemPlus => "+",
            Key.OemMinus => "-",
            Key.Add => "小键盘+",
            Key.Subtract => "小键盘-",
            Key.Multiply => "小键盘*",
            Key.Divide => "小键盘/",
            Key.Decimal => "小键盘.",
            _ => key.ToString()
        };
    }

    public static bool IsModifierOnlyKey(Key key) =>
        key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin or Key.System;

    public static bool TryBuildFromKeyEvent(KeyEventArgs e, out int modifiers, out int vk)
    {
        modifiers = 0;
        vk = 0;

        if (e.Key == Key.Escape)
            return true;

        if (IsModifierOnlyKey(e.Key))
            return false;

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) modifiers |= ModControl;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Alt)) modifiers |= ModAlt;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) modifiers |= ModShift;
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Windows)) modifiers |= ModWin;

        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        vk = KeyInterop.VirtualKeyFromKey(key);
        if (vk <= 0) return false;
        return true;
    }
}
