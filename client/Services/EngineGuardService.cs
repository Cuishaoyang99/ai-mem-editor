using System.Diagnostics;
using System.Windows.Threading;
using GameMemTool.Native;

namespace GameMemTool.Services;

public sealed class EngineGuardService : IDisposable
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private MainWindow? _main;
    private uint _attachedPid;

    public void Start(MainWindow main)
    {
        _main = main;
        _timer.Tick -= Timer_Tick;
        _timer.Tick += Timer_Tick;
        _timer.Start();
    }

    public void Stop()
    {
        _timer.Stop();
        _attachedPid = 0;
    }

    public void NotifyAttached(uint pid) => _attachedPid = pid;

    public void NotifyDetached() => _attachedPid = 0;

    private void Timer_Tick(object? sender, EventArgs e)
    {
        if (_main == null || _attachedPid == 0) return;
        if (!GmeNative.GME_IsAttached()) return;
        if (GmeNative.GME_GetAttachedPid() != _attachedPid)
        {
            _attachedPid = GmeNative.GME_GetAttachedPid();
            return;
        }

        if (IsProcessAlive(_attachedPid)) return;

        _attachedPid = 0;
        _main.Dispatcher.Invoke(() => _main.HandleTargetProcessExited());
    }

    private static bool IsProcessAlive(uint pid)
    {
        try
        {
            using var proc = Process.GetProcessById((int)pid);
            return !proc.HasExited;
        }
        catch
        {
            return false;
        }
    }

    public void Dispose() => _timer.Stop();
}
