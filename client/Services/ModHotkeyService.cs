using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using GameMemTool.Models;

namespace GameMemTool.Services;

public sealed class ModHotkeyService : IDisposable
{
    private const int WmHotkey = 0x0312;
    private const int BaseId = 0xB000;
    private readonly Dictionary<int, (string ProfileId, string ModId)> _idMap = [];
    private HwndSource? _source;
    private int _nextId = BaseId;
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
    }

    public void Reload()
    {
        UnregisterAll();
        if (_main == null || _source == null) return;

        var proc = _main.GetAttachedProcess();
        if (proc == null) return;

        var profile = _main.ResolveModifierProfile();
        if (profile?.Mods == null) return;

        var used = new HashSet<(int Modifiers, int Key)>();
        foreach (var mod in profile.Mods.Where(m => m.HotkeyKey > 0))
        {
            var combo = (mod.HotkeyModifiers, mod.HotkeyKey);
            if (!used.Add(combo))
            {
                _main.SetStatusMessage($"{ModNameHelper.GetDisplayLabel(mod.Name)} 热键重复，已跳过注册");
                continue;
            }

            var id = _nextId++;
            if (!RegisterHotKey(_source.Handle, id, (uint)mod.HotkeyModifiers, (uint)mod.HotkeyKey))
            {
                _main.SetStatusMessage($"{ModNameHelper.GetDisplayLabel(mod.Name)} 热键注册失败（可能冲突）");
                continue;
            }
            _idMap[id] = (profile.Id, mod.Id);
        }
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg != WmHotkey || _main == null) return IntPtr.Zero;
        var id = wParam.ToInt32();
        if (!_idMap.TryGetValue(id, out var target)) return IntPtr.Zero;
        handled = true;
        _main.Dispatcher.BeginInvoke(() => _main.ToggleGameMod(target.ProfileId, target.ModId));
        return IntPtr.Zero;
    }

    private void UnregisterAll()
    {
        if (_source == null) return;
        foreach (var id in _idMap.Keys.ToList())
            UnregisterHotKey(_source.Handle, id);
        _idMap.Clear();
        _nextId = BaseId;
    }

    public void Dispose()
    {
        UnregisterAll();
        _source?.RemoveHook(WndProc);
    }
}
