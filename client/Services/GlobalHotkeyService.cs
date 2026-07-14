using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace GameMemTool.Services;

public sealed class GlobalHotkeyService : IDisposable
{
    private const int WmHotkey = 0x0312;
    private readonly Dictionary<int, string> _idByHotkey = [];
    private readonly Dictionary<string, HotkeyBinding> _bindings = [];
    private HwndSource? _source;
    private int _nextId = 0xA000;
    private MainWindow? _main;

    [DllImport("user32.dll")]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll")]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    public void Attach(MainWindow main)
    {
        _main = main;
        var handle = new WindowInteropHelper(main).EnsureHandle();
        _source = HwndSource.FromHwnd(handle);
        _source?.AddHook(WndProc);
        Reload();
    }

    public void Reload()
    {
        UnregisterAll();
        _bindings.Clear();
        _idByHotkey.Clear();
        if (_main == null || _source == null) return;

        foreach (var b in HotkeySettingsStorage.Load())
        {
            if (b.Key <= 0) continue;
            var id = _nextId++;
            if (!RegisterHotKey(_source.Handle, id, (uint)b.Modifiers, (uint)b.Key))
                continue;
            _idByHotkey[id] = b.Id;
            _bindings[b.Id] = b;
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WmHotkey || _main == null) return IntPtr.Zero;
        var id = wParam.ToInt32();
        if (!_idByHotkey.TryGetValue(id, out var actionId)) return IntPtr.Zero;
        handled = true;
        _main.Dispatcher.BeginInvoke(() => _main.ExecuteHotkeyAction(actionId));
        return IntPtr.Zero;
    }

    private void UnregisterAll()
    {
        if (_source == null) return;
        foreach (var id in _idByHotkey.Keys.ToList())
            UnregisterHotKey(_source.Handle, id);
    }

    public void Dispose()
    {
        UnregisterAll();
        _source?.RemoveHook(WndProc);
    }
}
