using System.Collections.Concurrent;
using System.Windows.Threading;
using GameMemTool.Models;
using GameMemTool.Native;

namespace GameMemTool.Services;

public sealed class ModFreezeService : IDisposable
{
    private const int MaxConsecutiveFailures = 5;

    private readonly DispatcherTimer _timer;
    private readonly Dictionary<string, int> _failCounts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ulong> _addressCache = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, byte> _aobResolving = new(StringComparer.Ordinal);
    private MainWindow? _main;
    private SavedGameProfile? _profileSnapshot;
    private string? _profileId;

    public ModFreezeService()
    {
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(AppSettingsService.FreezeIntervalMs) };
    }

    public void Bind(MainWindow main)
    {
        _main = main;
        _timer.Tick -= Timer_Tick;
        _timer.Tick += Timer_Tick;
    }

    public void Start()
    {
        RefreshSnapshot();
        _failCounts.Clear();
        _timer.Interval = TimeSpan.FromMilliseconds(AppSettingsService.FreezeIntervalMs);
        _timer.Start();
    }

    public void Stop()
    {
        _timer.Stop();
        ClearCaches();
    }

    public void NotifyModsChanged(string? profileId = null)
    {
        _failCounts.Clear();
        _addressCache.Clear();
        RefreshSnapshot(profileId);
    }

    public void ResetMod(string modId)
    {
        if (string.IsNullOrWhiteSpace(modId)) return;
        _failCounts.Remove(modId);
        _addressCache.Remove(modId);
    }

    private void ClearCaches()
    {
        _failCounts.Clear();
        _addressCache.Clear();
        _aobResolving.Clear();
        _profileSnapshot = null;
        _profileId = null;
    }

    private void RefreshSnapshot(string? profileId = null)
    {
        if (_main == null) return;
        var profile = _main.ResolveModifierProfile();
        if (profile == null)
        {
            _profileSnapshot = null;
            _profileId = null;
            return;
        }
        _profileId = profile.Id;
        _profileSnapshot = profile;
    }

    private void Timer_Tick(object? sender, EventArgs e)
    {
        if (_main == null) return;
        if (!GmeNative.GME_IsAttached()) return;
        if (GmeNative.GME_IsScanRunning() || GmeNative.GME_IsSnapshotRunning()) return;

        if (_profileSnapshot == null)
            RefreshSnapshot();
        var profile = _profileSnapshot;
        if (profile?.Mods == null || profile.Mods.Count == 0) return;

        foreach (var mod in profile.Mods)
        {
            if (!mod.Enabled || !mod.ContinuousApply) continue;
            if (mod.IsAnyHookMod) continue;
            if (_failCounts.TryGetValue(mod.Id, out var fails) && fails >= MaxConsecutiveFailures)
                continue;

            if (TryApplyWithCache(mod, out var error))
            {
                _failCounts.Remove(mod.Id);
                continue;
            }

            var newFails = fails + 1;
            _failCounts[mod.Id] = newFails;
            if (newFails == MaxConsecutiveFailures)
            {
                var label = ModNameHelper.GetDisplayLabel(mod.Name);
                var msg = $"{label} 持续写入失败，已暂停至下次重新勾选";
                _main.SetStatusMessage(msg);
                if (_profileId != null)
                    _main.NotifyModFreezeFailed(_profileId, mod.Id, msg);
            }
            else if (!string.IsNullOrWhiteSpace(error))
            {
                _addressCache.Remove(mod.Id);
            }
        }
    }

    private bool TryApplyWithCache(GameModEntry mod, out string error)
    {
        error = "";
        var resolveType = mod.ResolveType?.ToLowerInvariant() ?? "static";

        if (resolveType == "aob")
        {
            if (!_addressCache.TryGetValue(mod.Id, out var cached))
            {
                QueueAobResolve(mod);
                if (!_addressCache.TryGetValue(mod.Id, out cached))
                {
                    error = "AOB 解析中";
                    return false;
                }
            }

            if (ProfileResolveHelper.TryWriteAtAddress(cached, mod, out error))
                return true;
            _addressCache.Remove(mod.Id);
            QueueAobResolve(mod);
            return false;
        }

        if (!_addressCache.TryGetValue(mod.Id, out var addr))
        {
            if (!ProfileResolveHelper.TryResolveAddress(mod, out addr, out error))
                return false;
            _addressCache[mod.Id] = addr;
        }

        if (ProfileResolveHelper.TryWriteAtAddress(addr, mod, out error))
            return true;

        _addressCache.Remove(mod.Id);
        if (!ProfileResolveHelper.TryResolveAddress(mod, out addr, out error))
            return false;
        _addressCache[mod.Id] = addr;
        return ProfileResolveHelper.TryWriteAtAddress(addr, mod, out error);
    }

    private void QueueAobResolve(GameModEntry mod)
    {
        if (!_aobResolving.TryAdd(mod.Id, 0))
            return;

        var modCopy = CloneMod(mod);
        Task.Run(() =>
        {
            try
            {
                if (ProfileResolveHelper.TryResolveAob(modCopy, out var addr, out _))
                {
                    _main?.Dispatcher.BeginInvoke(() =>
                    {
                        _addressCache[modCopy.Id] = addr;
                    });
                }
            }
            finally
            {
                _aobResolving.TryRemove(modCopy.Id, out _);
            }
        });
    }

    private static GameModEntry CloneMod(GameModEntry mod) => new()
    {
        Id = mod.Id,
        Name = mod.Name,
        ResolveType = mod.ResolveType,
        ValueType = mod.ValueType,
        TargetValue = mod.TargetValue,
        StaticAddress = mod.StaticAddress,
        Module = mod.Module,
        BaseOffsetHex = mod.BaseOffsetHex,
        Offsets = mod.Offsets.ToList(),
        AobPattern = mod.AobPattern,
        ModKind = mod.ModKind,
        Multiplier = mod.Multiplier,
        ContinuousApply = mod.ContinuousApply,
        Enabled = mod.Enabled
    };

    public void Dispose()
    {
        _timer.Stop();
        _timer.Tick -= Timer_Tick;
    }
}
