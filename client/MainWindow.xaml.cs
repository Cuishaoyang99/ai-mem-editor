using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Input;
using GameMemTool.Ai;
using GameMemTool.Controls;
using GameMemTool.Help;
using GameMemTool.Models;
using GameMemTool.Native;
using GameMemTool.Services;
using GameMemTool.Windows;

namespace GameMemTool;

public partial class MainWindow : Window
{
    private const int MaxDisplayResults = 20000;
    private const int InitialResultBatchSize = 2000;
    private const int ResultAppendBatchSize = 2000;
    private readonly DispatcherTimer _scanTimer = new() { Interval = TimeSpan.FromMilliseconds(200) };
    private bool _dllLoaded;
    private bool _loadingResults;
    private ProcessEntry? _attachedProcess;
    private readonly ObservableCollection<AddressListItem> _addressList = [];
    private readonly ObservableCollection<ScanResultItem> _foundResults = [];
    private readonly ValueRefreshService _valueRefreshService = new();
    private MemoryViewWindow? _memoryViewWindow;
    private AiChatWindow? _aiChatWindow;
    private Point _addressDragStart;
    private AddressListItem? _addressDragItem;
    private bool _addressDragPending;
    private AddressListItem? _addressListContextItem;
    private Point _foundDragStart;
    private ScanResultItem? _foundDragItem;
    private bool _foundDragPending;
    private GameModifierLauncherWindow? _gameModifierLauncher;
    private readonly Dictionary<string, GameModifierPageWindow> _gameModifierPages = new();
    private readonly EngineGuardService _engineGuard = new();
    private readonly GlobalHotkeyService _hotkeyService = new();
    private readonly ModHotkeyService _modHotkeyService = new();
    private readonly ModFreezeService _modFreezeService = new();
    private readonly HookModService _hookModService = new();
    private string? _activeModifierProfileId;
    private GmeScanMode _lastNewScanMode = GmeScanMode.Exact;
    private bool _scanComboIsNextPhase;
    private bool _aobScanPending;
    private string? _lastAobScanPattern;
    private bool _aiExperiencePending;

    private const int ValueTypeIndexAob = 9;

    public MainWindow()
    {
        InitializeComponent();
        GridAddressList.ItemsSource = _addressList;
        GridResults.ItemsSource = _foundResults;
        _addressList.CollectionChanged += (_, _) =>
        {
            UpdateAddressListCount();
            UpdateAddressToolbarState();
        };
        _scanTimer.Tick += ScanTimer_Tick;
        HelpModeService.HelpModeChanged += _ => Dispatcher.Invoke(UpdateHelpBarUi);
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        try
        {
            EnsureDllLoaded();
            GmeNative.GME_EnableDebugPrivilege();
            GmeNative.GME_SetScanResultLimit(100000);
            _valueRefreshService.Bind(this, _addressList, _foundResults, GridResults);
            UpdateProcessBar(null);
            UpdateHelpBarUi();
            UpdateUndoButtonState();
            LoadAddressListFromStorage();
            SetScanComboNewScanOptions(_lastNewScanMode);
            _engineGuard.Start(this);
            _hotkeyService.Attach(this);
            _modHotkeyService.Attach(this);
            _modFreezeService.Bind(this);
            _hookModService.Bind(this);
            SavedGameStorage.LoadFailed += OnSavedGamesLoadFailed;
            TxtStatus.Text = "就绪 | 请点击「加载进程」选择目标";
            AiPanel.Initialize(this);
            ApplyAiPanelFromConfig();
            UpdateAddressToolbarState();
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "初始化失败", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void Window_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        SaveAiPanelConfig();
        SaveAddressListToStorage();
        _memoryViewWindow?.ForceClose();
        _aiChatWindow?.ForceClose();
        foreach (var page in _gameModifierPages.Values.ToList())
            page.Close();
        _gameModifierPages.Clear();
        _gameModifierLauncher?.Close();
        _hotkeyService.Dispose();
        _modHotkeyService.Dispose();
        _modFreezeService.Dispose();
        SavedGameStorage.LoadFailed -= OnSavedGamesLoadFailed;
        _engineGuard.Dispose();
        _valueRefreshService.Dispose();
        ShutdownEngine(fast: true);
    }

    private void ShutdownEngine(bool fast)
    {
        _scanTimer.Stop();
        if (!_dllLoaded) return;
        AobScanCacheService.Clear();
        GmeNative.GME_CancelScan();
        GmeNative.GME_CancelAobScan();
        GmeNative.GME_CancelPointerScan();
        GmeNative.GME_StopDebugSession();
        if (fast)
            GmeNative.GME_DetachProcessFast();
        else
            GmeNative.GME_DetachProcess();
    }

    private MemoryViewWindow GetOrCreateMemoryView()
    {
        if (_memoryViewWindow == null)
        {
            _memoryViewWindow = new MemoryViewWindow { Owner = this };
            _memoryViewWindow.GetFoundWriteContext = () =>
            {
                if (GridResults.SelectedItem is ScanResultItem item)
                    return new FoundWriteContext(item.Address, item.Raw.ValueType);
                return null;
            };
            _memoryViewWindow.GetScanValueText = () => TxtScanValue.Text;
            _memoryViewWindow.GetAttachedProcessName = () => GetAttachedProcess()?.Name;
        }
        return _memoryViewWindow;
    }

    private void OpenMemoryViewAt(ulong addr)
    {
        var win = GetOrCreateMemoryView();
        win.NavigateToAddress(addr);
        win.ShowAndFocus();
    }

    private AiChatWindow GetOrCreateAiChat()
    {
        if (_aiChatWindow is not { IsLoaded: true })
            _aiChatWindow = new AiChatWindow(this) { Owner = this };
        return _aiChatWindow;
    }

    private void BtnOpenAiChat_Click(object sender, RoutedEventArgs e) => ToggleAiPanel();

    private void MenuAiChatPopup_Click(object sender, RoutedEventArgs e) =>
        GetOrCreateAiChat().ShowAndFocus();

    private void ToggleAiPanel()
    {
        var cfg = AiConfigStorage.Load();
        var makeVisible = !cfg.AiPanelVisible;
        SetAiPanelVisible(makeVisible);
        if (makeVisible)
            AiPanel.FocusInput();
    }

    private void SetAiPanelVisible(bool visible)
    {
        AiPanel.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        AiPanelSplitter.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
        if (visible)
        {
            ColAiPanel.Width = new GridLength(4, GridUnitType.Star);
            ColAiSplitter.Width = new GridLength(4);
            ColAiPanel.MinWidth = 280;
        }
        else
        {
            ColAiPanel.MinWidth = 0;
            ColAiPanel.Width = new GridLength(0);
            ColAiSplitter.Width = new GridLength(0);
        }

        var c = AiConfigStorage.Load();
        c.AiPanelVisible = visible;
        AiConfigStorage.Save(c);
        BtnOpenAiChat.Content = visible ? "AI助手" : "显示AI";
    }

    private void ApplyAiPanelFromConfig()
    {
        var cfg = AiConfigStorage.Load();
        SetAiPanelVisible(cfg.AiPanelVisible);
    }

    private void SaveAiPanelConfig()
    {
        var cfg = AiConfigStorage.Load();
        cfg.AiPanelVisible = AiPanel.Visibility == Visibility.Visible;
        AiConfigStorage.Save(cfg);
    }

    private void AiPanelSplitter_DragCompleted(object sender, System.Windows.Controls.Primitives.DragCompletedEventArgs e)
    {
    }

    public void EnsureAiPanelVisible()
    {
        if (AiPanel.Visibility != Visibility.Visible)
            SetAiPanelVisible(true);
    }

    public void OpenAiChatForAddress(ulong addr, GmeValueType type, string? description = null)
    {
        var cfg = AiConfigStorage.Load();
        if (!cfg.AiPanelVisible)
            SetAiPanelVisible(true);
        AiPanel.StartWithAddressContext(addr, type, description);
        AiPanel.FocusInput();
    }

    public string? ActiveModifierProfileId => _activeModifierProfileId;

    public void SetActiveModifierProfile(string profileId) => _activeModifierProfileId = profileId;

    public SavedGameProfile? ResolveModifierProfile(string? processName = null)
    {
        processName ??= GetAttachedProcess()?.Name;
        if (string.IsNullOrWhiteSpace(processName)) return null;
        return SavedGameStorage.FindByProcessName(processName, _activeModifierProfileId);
    }

    public void ReloadModHotkeys()
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.Invoke(ReloadModHotkeys); return; }
        _modHotkeyService.Reload();
    }

    public void NotifyModFreeze(string? profileId = null)
    {
        _modFreezeService.NotifyModsChanged(profileId);
        _hookModService.SyncProfile(profileId);
    }

    public HookModService HookMods => _hookModService;

    public bool ConsumeAiExperiencePending()
    {
        if (!_aiExperiencePending) return false;
        _aiExperiencePending = false;
        return true;
    }

    public void NotifyModifierPagesChanged(string? profileId = null)
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.Invoke(() => NotifyModifierPagesChanged(profileId)); return; }
        foreach (var kv in _gameModifierPages.ToList())
        {
            if (profileId != null && kv.Key != profileId) continue;
            var latest = SavedGameStorage.FindById(kv.Key);
            if (latest != null)
                kv.Value.RefreshProfile(latest);
        }
    }

    public void NotifyModFreezeFailed(string profileId, string modId, string message)
    {
        if (_gameModifierPages.TryGetValue(profileId, out var page))
            page.SetFreezeWarning(message);
    }

    private void OnSavedGamesLoadFailed(string error) =>
        Dispatcher.BeginInvoke(() =>
            SetStatusMessage($"读取修改器配置失败: {error}（已使用上次缓存）"));

    public void SetStatusMessage(string message)
    {
        if (!Dispatcher.CheckAccess()) { Dispatcher.Invoke(() => SetStatusMessage(message)); return; }
        TxtStatus.Text = message;
    }

    public void ToggleGameMod(string profileId, string modId)
    {
        var all = SavedGameStorage.LoadAll();
        var profile = all.FirstOrDefault(g => g.Id == profileId);
        if (profile == null) return;
        var mod = profile.Mods.FirstOrDefault(m => m.Id == modId);
        if (mod == null) return;

        mod.Enabled = !mod.Enabled;
        SavedGameStorage.SaveAll(all);
        _modFreezeService.ResetMod(modId);
        NotifyModFreeze(profileId);

        if (_gameModifierPages.TryGetValue(profileId, out var page))
        {
            page.RefreshProfile(profile);
            page.SetStatusForMod(mod);
        }

        var proc = GetAttachedProcess();
        if (mod.Enabled && proc != null &&
            string.Equals(proc.Name, profile.ProcessName, StringComparison.OrdinalIgnoreCase))
        {
            var label = ModNameHelper.GetDisplayLabel(mod.Name);
            if (SavedGameApplyService.TryApplyMod(mod, out var error))
            {
                var msg = mod.IsToggleMod ? $"{label} 已开启" : $"{label} → {mod.TargetValue} 已生效";
                SetStatusMessage(msg);
            }
            else
                SetStatusMessage($"{label} 失败: {error}");
        }
        else
            SetStatusMessage($"{ModNameHelper.GetDisplayLabel(mod.Name)} 已关闭");
    }

    public void OpenGameModifierPage(SavedGameProfile profile)
    {
        var latest = SavedGameStorage.FindById(profile.Id) ?? profile;
        SetActiveModifierProfile(latest.Id);
        if (_gameModifierPages.TryGetValue(latest.Id, out var existing))
        {
            existing.RefreshProfile(latest);
            existing.UpdateAttachHint();
            existing.Show();
            existing.Activate();
            return;
        }
        var page = new GameModifierPageWindow(this, latest) { Owner = this };
        page.Closed += (_, _) =>
        {
            _gameModifierPages.Remove(latest.Id);
            if (_gameModifierPages.Count == 0)
                _activeModifierProfileId = null;
            RestoreMainWindowAfterChildClosed();
        };
        _gameModifierPages[latest.Id] = page;
        page.Show();
        page.Activate();
    }

    private void RestoreMainWindowAfterChildClosed()
    {
        Dispatcher.BeginInvoke(() =>
        {
            if (WindowState == WindowState.Minimized)
                WindowState = WindowState.Normal;
            Show();
            Activate();
            Focus();
        });
    }

    public void OpenGameModifierPageByProcessName(string processName)
    {
        var profile = ResolveModifierProfile(processName);
        if (profile != null)
            OpenGameModifierPage(profile);
    }

    public void CloseGameModifierPage(string profileId)
    {
        if (_gameModifierPages.TryGetValue(profileId, out var page))
            page.Close();
    }

    private void OpenGameModifierLauncher()
    {
        if (_gameModifierLauncher is { IsLoaded: true })
        {
            _gameModifierLauncher.Show();
            _gameModifierLauncher.Activate();
            return;
        }
        _gameModifierLauncher = new GameModifierLauncherWindow(this) { Owner = this };
        _gameModifierLauncher.Closed += (_, _) =>
        {
            _gameModifierLauncher = null;
            RestoreMainWindowAfterChildClosed();
        };
        _gameModifierLauncher.Show();
    }

    private void BtnOpenGameModifier_Click(object sender, RoutedEventArgs e)
    {
        var proc = GetAttachedProcess();
        if (proc != null)
        {
            var profile = ResolveModifierProfile(proc.Name);
            if (profile != null)
            {
                OpenGameModifierPage(profile);
                return;
            }
        }
        OpenGameModifierLauncher();
    }

    public void HandleTargetProcessExited()
    {
        if (!GmeNative.GME_IsAttached()) return;
        ShutdownEngine(fast: true);
        _engineGuard.NotifyDetached();
        UpdateProcessBar(null);
        TxtStatus.Text = "目标进程已退出，已自动分离";
        TxtFoundCount.Text = "0";
    }

    public void ExecuteHotkeyAction(string actionId)
    {
        switch (actionId)
        {
            case "newScan":
                if (GmeNative.GME_IsAttached())
                    BtnScan_Click(this, new RoutedEventArgs());
                break;
            case "aiChat":
                GetOrCreateAiChat().ShowAndFocus();
                break;
            case "gameModifier":
                BtnOpenGameModifier_Click(this, new RoutedEventArgs());
                break;
        }
    }

    public void ShowEngineError(string operation, string? detail = null)
    {
        var msg = string.IsNullOrWhiteSpace(detail) ? GmeNative.GetLastError() : detail;
        if (string.IsNullOrWhiteSpace(msg)) msg = "未知错误";
        MessageBox.Show($"{operation}\n{msg}", "引擎错误", MessageBoxButton.OK, MessageBoxImage.Warning);
        TxtStatus.Text = operation;
    }

    private void MenuHotkeySettings_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new HotkeySettingsWindow { Owner = this };
        dlg.Saved += () => _hotkeyService.Reload();
        dlg.ShowDialog();
    }

    public void AddResolvedAddress(string description, ulong addr, GmeValueType type)
    {
        _addressList.Add(new AddressListItem
        {
            Description = description,
            Address = addr,
            ValueType = type,
            ValueText = ReadValueText(addr, type)
        });
        UpdateAddressListCount();
    }

    private static string ReadValueText(ulong addr, GmeValueType type) =>
        ValueRefreshService.ReadValueText(addr, type);

    private void MenuAiSettings_Click(object sender, RoutedEventArgs e)
    {
        new AiSettingsWindow { Owner = this }.ShowDialog();
    }

    public string GetScanValueText() => TxtScanValue.Text;

    public int GetSelectedValueTypeIndex() => CmbValueType.SelectedIndex;

    public ProcessEntry? GetAttachedProcess() => _attachedProcess;

    public IReadOnlyList<ScanResultItem> GetFoundResults() => _foundResults.ToList();

    public uint GetScanFlagsForValue(GmeValueType type, string valueText) =>
        CollectUiScanFlags() | GmeNative.GetScanFlags(type, valueText);

    public uint CollectUiScanFlags()
    {
        uint flags = 0;
        if (ChkExcludeSystemModules.IsChecked == true)
            flags |= (uint)GmeScanFlags.ExcludeSystemModules;
        if (ChkScanWritable.IsChecked == true)
            flags |= (uint)GmeScanFlags.Writable;
        if (ChkScanPrivate.IsChecked == true)
            flags |= (uint)GmeScanFlags.Private;
        if (ChkScanImage.IsChecked == true)
            flags |= (uint)GmeScanFlags.Image;

        if (CmbScanMode.SelectedItem is ComboBoxItem { Tag: string tag })
        {
            if (tag is "new:ExactGt")
                flags |= (uint)GmeScanFlags.CompareGreater;
            else if (tag is "new:ExactLt")
                flags |= (uint)GmeScanFlags.CompareLess;
        }
        return flags;
    }

    public async Task WaitForScanCompleteAsync(CancellationToken ct = default)
    {
        var deadline = DateTime.UtcNow.AddSeconds(120);
        while (GmeNative.GME_IsScanRunning() || GmeNative.GME_IsSnapshotRunning())
        {
            ct.ThrowIfCancellationRequested();
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("扫描等待超时（120秒）");
            await Task.Delay(200, ct).ConfigureAwait(false);
        }
    }

    public async Task EnsureScanResultsLoadedAsync(CancellationToken ct = default)
    {
        if (_foundResults.Count > 0) return;
        await ReloadScanResultsAsync(ct).ConfigureAwait(false);
    }

    public async Task ReloadScanResultsAsync(CancellationToken ct = default)
    {
        if (!GmeNative.GME_GetScanResultCount(out var count) || count == 0)
        {
            await Dispatcher.InvokeAsync(() =>
            {
                _foundResults.Clear();
                TxtFoundCount.Text = "0";
            });
            return;
        }

        await Dispatcher.InvokeAsync(LoadScanResults);
        while (_loadingResults)
        {
            ct.ThrowIfCancellationRequested();
            await Task.Delay(50, ct).ConfigureAwait(false);
        }
    }

    public void ApplyScanUiState(GmeValueType type, string value)
    {
        CmbValueType.SelectedIndex = type switch
        {
            GmeValueType.All => 0,
            GmeValueType.Byte => 1,
            GmeValueType.Int16 => 2,
            GmeValueType.Int32 => 3,
            GmeValueType.Int64 => 4,
            GmeValueType.Float => 5,
            GmeValueType.Double => 6,
            GmeValueType.Utf8 => 7,
            GmeValueType.Utf16 => 8,
            _ => 3
        };
        if (!string.IsNullOrEmpty(value))
            TxtScanValue.Text = value;
    }

    public IReadOnlyList<ScanResultItem> ReadEngineScanResults(int limit = 20)
    {
        var list = new List<ScanResultItem>();
        if (!GmeNative.GME_GetScanResultCount(out var count) || count == 0)
            return list;
        var take = Math.Min((int)count, limit);
        for (uint i = 0; i < take; i++)
        {
            if (!GmeNative.GME_GetScanResult(i, out var r)) continue;
            list.Add(CreateScanResultItem(r));
        }
        return list;
    }

    public uint GetEngineScanResultCount()
    {
        return GmeNative.GME_GetScanResultCount(out var count) ? count : 0;
    }

    public string BuildFoundContextSummary(int limit = 5)
    {
        var items = ReadEngineScanResults(limit);
        var source = items.Count > 0 ? "引擎" : "";
        if (items.Count == 0)
        {
            items = GetFoundResults().Take(limit).ToList();
            source = items.Count > 0 ? "Found UI" : "";
        }
        if (items.Count == 0) return "";

        var total = GetEngineScanResultCount();
        if (total == 0) total = (uint)items.Count;
        var sb = new System.Text.StringBuilder();
        sb.AppendLine($"## 当前 Found 摘要（{source}，共 {total} 条）");
        foreach (var item in items.Take(limit))
            sb.AppendLine($"0x{item.Address:X} | {item.ValueText} | {item.TypeText} | {item.ModuleName}{item.ModuleOffsetHex}");
        return sb.ToString().TrimEnd();
    }

    public IReadOnlyList<AddressListItem> GetAddressListItems() => _addressList.ToList();

    public AddressListItem? GetSelectedAddressListItem()
    {
        if (!Dispatcher.CheckAccess()) return Dispatcher.Invoke(GetSelectedAddressListItem);
        return GridAddressList.SelectedItem as AddressListItem;
    }

    public bool TryGetLastScanMode(out GmeScanMode mode)
    {
        mode = GmeScanMode.Exact;
        return _dllLoaded && GmeNative.GME_GetLastScanMode(out mode);
    }

    public void ApplyAiHighlights(IReadOnlyList<AiTopAddressItem> top3)
    {
        foreach (var item in _foundResults)
        {
            item.AiTag = "";
            item.AiConfidence = 0;
        }

        for (var i = 0; i < top3.Count; i++)
        {
            if (!AiResponseParser.TryParseAddress(top3[i].Address, out var addr)) continue;
            var item = _foundResults.FirstOrDefault(x => x.Address == addr);
            if (item == null) continue;
            item.AiTag = $"Top{i + 1}";
            item.AiConfidence = top3[i].Confidence;
        }

        GridResults.Items.Refresh();
    }

    private void ClearAiHighlights()
    {
        foreach (var item in _foundResults)
        {
            item.AiTag = "";
            item.AiConfidence = 0;
        }
        GridResults.Items.Refresh();
    }

    private void EnsureDllLoaded()
    {
        var baseDir = AppDomain.CurrentDomain.BaseDirectory;
        var arch = Environment.Is64BitProcess ? "x64" : "x86";
        var dllPath = Path.Combine(baseDir, "GameMemEngine.dll");
        if (!File.Exists(dllPath))
        {
            var alt = Path.Combine(baseDir, "..", "..", "..", "..", "bin", arch, "GameMemEngine.dll");
            alt = Path.GetFullPath(alt);
            if (File.Exists(alt))
                dllPath = alt;
        }
        DllPeHelper.ValidateForCurrentProcess(dllPath, "GameMemEngine.dll");
        NativeMethods.LoadLibrary(dllPath);
        _dllLoaded = true;
    }

    private void UpdateProcessBar(ProcessEntry? proc)
    {
        _attachedProcess = proc;
        if (proc == null)
        {
            BtnOpenProcess.Style = (Style)FindResource("CeOpenProcessButtonStyle");
            ImgProcessIcon.Source = null;
            TxtProcessLabel.Text = "加载进程";
            BtnPauseProcess.IsEnabled = false;
            BtnPauseProcess.Content = "暂停";
            TxtStatus.Text = GmeNative.GME_IsAttached() ? TxtStatus.Text : "未附加进程";
            NotifyGameModifierPagesAttachChanged();
            ReloadModHotkeys();
            _modFreezeService.Stop();
            UpdateAddressToolbarState();
            return;
        }
        BtnOpenProcess.Style = (Style)FindResource("CeProcessLoadedButtonStyle");
        ImgProcessIcon.Source = proc.Icon;
        TxtProcessLabel.Text = proc.Name;
        BtnPauseProcess.IsEnabled = true;
        BtnPauseProcess.Content = GmeNative.GME_IsProcessSuspended() ? "继续" : "暂停";
        TxtStatus.Text = $"已附加 | PID {proc.Pid} | {proc.ArchLabel}位 | {proc.WindowTitle}";
        NotifyGameModifierPagesAttachChanged();
        ReloadModHotkeys();
        _modFreezeService.Start();
        UpdateAddressToolbarState();
    }

    private void UpdateAddressToolbarState()
    {
        var attached = GmeNative.GME_IsAttached();
        var hasSelection = GridAddressList.SelectedItems.Count > 0;
        var hasItems = _addressList.Count > 0;

        BtnSelectAllAddressList.IsEnabled = hasItems;
        BtnRemoveFromList.IsEnabled = hasSelection;
        BtnClearAddressList.IsEnabled = hasItems;
        BtnSendAddressToAi.IsEnabled = hasSelection;
    }

    private void GridAddressList_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        UpdateAddressToolbarState();

    private void NotifyGameModifierPagesAttachChanged()
    {
        foreach (var page in _gameModifierPages.Values)
            page.UpdateAttachHint();
    }

    private void BtnOpenProcess_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new ProcessPickerWindow { Owner = this };
        if (dlg.ShowDialog() != true || dlg.SelectedProcess == null) return;

        var proc = dlg.SelectedProcess;
        if (proc.Is64Bit != Environment.Is64BitProcess)
        {
            var r = MessageBox.Show(
                $"目标进程是 {proc.ArchLabel} 位，当前客户端是 {(Environment.Is64BitProcess ? "64" : "32")} 位。\n" +
                "架构不匹配可能无法正常工作。是否仍要附加？",
                "架构警告", MessageBoxButton.YesNo, MessageBoxImage.Warning);
            if (r != MessageBoxResult.Yes) return;
        }

        if (_addressList.Count > 0)
        {
            var clearAsk = MessageBox.Show(
                $"当前地址列表有 {_addressList.Count} 条记录。\n加载新进程是否清空地址列表？",
                "加载进程",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question);
            if (clearAsk == MessageBoxResult.Cancel) return;
            if (clearAsk == MessageBoxResult.Yes)
                ClearAddressList();
        }

        GmeNative.GME_ResetScanResults();
        GmeNative.GME_StopDebugSession();
        if (GmeNative.GME_AttachProcess(proc.Pid))
        {
            UpdateProcessBar(proc);
            _engineGuard.NotifyAttached(proc.Pid);
            _foundResults.Clear();
            TxtFoundCount.Text = "0";
            ClearAiHighlights();
            _lastNewScanMode = GmeScanMode.Exact;
            SetScanComboNewScanOptions(_lastNewScanMode);
            _aiExperiencePending = true;
            PromptApplySavedGame(proc.Name);
        }
        else
            ShowEngineError("附加失败");
    }

    private void PromptApplySavedGame(string processName)
    {
        var profile = ResolveModifierProfile(processName);
        if (profile == null || profile.Mods.Count == 0) return;

        var enabledCount = profile.Mods.Count(m => m.Enabled);
        var r = MessageBox.Show(
            $"检测到「{profile.DisplayName}」的修改器（{profile.Mods.Count} 项，{enabledCount} 项已启用）。\n是否打开修改器？",
            "已存修改器", MessageBoxButton.YesNo, MessageBoxImage.Question);
        if (r != MessageBoxResult.Yes) return;

        OpenGameModifierPage(profile);
    }

    private void MenuGameModifier_Click(object sender, RoutedEventArgs e) =>
        BtnOpenGameModifier_Click(sender, e);

    private bool IsAobScanSelected() => CmbValueType.SelectedIndex == ValueTypeIndexAob;

    private GmeValueType GetSelectedValueType() => CmbValueType.SelectedIndex switch
    {
        0 => GmeValueType.All,
        1 => GmeValueType.Byte,
        2 => GmeValueType.Int16,
        3 => GmeValueType.Int32,
        4 => GmeValueType.Int64,
        5 => GmeValueType.Float,
        6 => GmeValueType.Double,
        7 => GmeValueType.Utf8,
        8 => GmeValueType.Utf16,
        _ => GmeValueType.Int32
    };

    private static ComboBoxItem MakeScanItem(string label, string tag) =>
        new() { Content = label, Tag = tag };

    private void SetScanComboNewScanOptions(GmeScanMode select = GmeScanMode.Exact)
    {
        _scanComboIsNextPhase = false;
        CmbScanMode.Items.Clear();
        CmbScanMode.Items.Add(MakeScanItem("精确数值", "new:Exact"));
        CmbScanMode.Items.Add(MakeScanItem("大于数值", "new:ExactGt"));
        CmbScanMode.Items.Add(MakeScanItem("小于数值", "new:ExactLt"));
        CmbScanMode.Items.Add(MakeScanItem("未知初始数值", "new:Fuzzy"));
        CmbScanMode.Items.Add(MakeScanItem("加密扫描", "new:Encrypted"));
        CmbScanMode.SelectedIndex = select switch
        {
            GmeScanMode.Fuzzy => 3,
            GmeScanMode.Encrypted => 4,
            _ => 0
        };
    }

    private void SetScanComboFuzzyNextOptions(GmeFuzzyFilter select = GmeFuzzyFilter.Changed)
    {
        _scanComboIsNextPhase = true;
        var items = new (string label, string tag, GmeFuzzyFilter filter)[]
        {
            ("全部", "next:All", GmeFuzzyFilter.All),
            ("未知初值", "next:Unknown", GmeFuzzyFilter.Unknown),
            ("变化", "next:Changed", GmeFuzzyFilter.Changed),
            ("不变", "next:Unchanged", GmeFuzzyFilter.Unchanged),
            ("增大", "next:Increased", GmeFuzzyFilter.Increased),
            ("减小", "next:Decreased", GmeFuzzyFilter.Decreased),
        };
        CmbScanMode.Items.Clear();
        var sel = 2;
        for (var i = 0; i < items.Length; i++)
        {
            CmbScanMode.Items.Add(MakeScanItem(items[i].label, items[i].tag));
            if (items[i].filter == select) sel = i;
        }
        CmbScanMode.SelectedIndex = sel;
    }

    private void SetScanComboExactNextOptions()
    {
        _scanComboIsNextPhase = true;
        CmbScanMode.Items.Clear();
        CmbScanMode.Items.Add(MakeScanItem("精确数值", "next:Exact"));
        CmbScanMode.SelectedIndex = 0;
    }

    private void SetScanComboEncryptedNextOptions()
    {
        _scanComboIsNextPhase = true;
        CmbScanMode.Items.Clear();
        CmbScanMode.Items.Add(MakeScanItem("加密扫描", "next:Encrypted"));
        CmbScanMode.SelectedIndex = 0;
    }

    private void UpdateScanComboForState()
    {
        if (!_dllLoaded) return;
        if (!GmeNative.GME_GetScanResultCount(out var count) || count == 0)
        {
            SetScanComboNewScanOptions(_lastNewScanMode);
            return;
        }
        if (!GmeNative.GME_GetLastScanMode(out var mode))
        {
            SetScanComboNewScanOptions(_lastNewScanMode);
            return;
        }
        switch (mode)
        {
            case GmeScanMode.Fuzzy:
                SetScanComboFuzzyNextOptions();
                break;
            case GmeScanMode.Encrypted:
                SetScanComboEncryptedNextOptions();
                break;
            default:
                SetScanComboExactNextOptions();
                break;
        }
    }

    private GmeScanMode GetSelectedNewScanMode()
    {
        if (CmbScanMode.SelectedItem is ComboBoxItem { Tag: string tag })
        {
            return tag switch
            {
                "new:Fuzzy" => GmeScanMode.Fuzzy,
                "new:Encrypted" => GmeScanMode.Encrypted,
                _ => GmeScanMode.Exact
            };
        }
        return _lastNewScanMode;
    }

    private GmeFuzzyFilter GetSelectedFuzzyFilter()
    {
        if (CmbScanMode.SelectedItem is ComboBoxItem { Tag: string tag })
        {
            return tag switch
            {
                "next:All" => GmeFuzzyFilter.All,
                "next:Unknown" => GmeFuzzyFilter.Unknown,
                "next:Unchanged" => GmeFuzzyFilter.Unchanged,
                "next:Increased" => GmeFuzzyFilter.Increased,
                "next:Decreased" => GmeFuzzyFilter.Decreased,
                _ => GmeFuzzyFilter.Changed
            };
        }
        return GmeFuzzyFilter.Changed;
    }

    private void EnsureScanComboNewScanPhase()
    {
        if (!_scanComboIsNextPhase) return;
        SetScanComboNewScanOptions(_lastNewScanMode);
    }

    private GmeValueType GetParseValueType(GmeValueType selected) =>
        selected is GmeValueType.All or GmeValueType.Utf8 or GmeValueType.Utf16
            ? GmeValueType.Int32
            : selected;

    private bool TryGetScanValueBytes(out byte[] valueBytes, out GmeValueType type)
    {
        type = GetSelectedValueType();
        var text = TxtScanValue.Text.Trim();
        if (string.IsNullOrEmpty(text))
        {
            MessageBox.Show("请输入扫描数值或字符串");
            valueBytes = [];
            return false;
        }

        try
        {
            if (type is GmeValueType.Utf8 or GmeValueType.Utf16)
                valueBytes = GmeNative.ValueToBytes(type, text);
            else
                valueBytes = GmeNative.ValueToBytes(GetParseValueType(type), text);
            return true;
        }
        catch
        {
            MessageBox.Show("数值格式无效");
            valueBytes = [];
            return false;
        }
    }

    private void LoadAddressListFromStorage()
    {
        _addressList.Clear();
        foreach (var item in AddressListStorage.Load())
            _addressList.Add(item);
        UpdateAddressListCount();
    }

    private void SaveAddressListToStorage() => AddressListStorage.Save(_addressList);

    private void UpdateAddressListCount() => TxtAddressListCount.Text = _addressList.Count.ToString();

    private void ClearAddressList()
    {
        _addressList.Clear();
        SaveAddressListToStorage();
    }

    private void SetScanButtonsEnabled(bool enabled)
    {
        BtnScan.IsEnabled = enabled;
        BtnNextScan.IsEnabled = enabled;
        BtnEncScan.IsEnabled = enabled;
        UpdateUndoButtonState();
    }

    private void UpdateUndoButtonState()
    {
        BtnUndoScan.IsEnabled = _dllLoaded && GmeNative.GME_CanUndoScan() &&
                                !GmeNative.GME_IsScanRunning() && !GmeNative.GME_IsSnapshotRunning();
    }

    private void BeginBackgroundWork(string statusText)
    {
        SetScanButtonsEnabled(false);
        ScanProgress.Value = 0;
        TxtScanStatus.Text = statusText;
        _scanTimer.Start();
    }

    private void BtnPauseProcess_Click(object sender, RoutedEventArgs e)
    {
        if (!GmeNative.GME_IsAttached())
        {
            MessageBox.Show("请先加载进程。", "暂停", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (GmeNative.GME_IsProcessSuspended())
        {
            if (GmeNative.GME_ResumeProcess())
            {
                BtnPauseProcess.Content = "暂停";
                TxtStatus.Text = _attachedProcess != null
                    ? $"已附加 | PID {_attachedProcess.Pid} | {_attachedProcess.ArchLabel}位 | {_attachedProcess.WindowTitle}"
                    : TxtStatus.Text;
            }
            else
                ShowEngineError("无法继续进程");
            return;
        }

        if (GmeNative.GME_SuspendProcess())
        {
            BtnPauseProcess.Content = "继续";
            TxtStatus.Text = _attachedProcess != null
                ? $"已暂停 | PID {_attachedProcess.Pid} | {_attachedProcess.Name}"
                : "已暂停";
        }
        else
            MessageBox.Show(GmeNative.GetLastError(), "无法暂停进程", MessageBoxButton.OK, MessageBoxImage.Warning);
    }

    private void DetachFromProcess()
    {
        ShutdownEngine(fast: false);
        _engineGuard.NotifyDetached();
        UpdateProcessBar(null);
        TxtStatus.Text = "已分离";
        TxtFoundCount.Text = "0";
        _foundResults.Clear();
        ClearAddressList();
        _lastNewScanMode = GmeScanMode.Exact;
        SetScanComboNewScanOptions(_lastNewScanMode);
        ScanProgress.Value = 0;
    }

    private void MenuExit_Click(object sender, RoutedEventArgs e) => Close();

    private void MenuHelpOverview_Click(object sender, RoutedEventArgs e)
    {
        new HelpOverviewWindow { Owner = this }.ShowDialog();
    }

    private void BtnHelpToggle_Click(object sender, RoutedEventArgs e)
    {
        HelpModeService.Toggle();
    }

    private void UpdateHelpBarUi()
    {
        if (HelpModeService.IsHelpModeEnabled)
        {
            BtnHelpToggle.Background = new SolidColorBrush(Color.FromRgb(0xFF, 0xF8, 0xDC));
            BtnHelpToggle.Foreground = new SolidColorBrush(Color.FromRgb(0x00, 0x66, 0x00));
            BtnHelpToggle.ToolTip = "帮助模式已开启 — 将鼠标移到按钮或下拉框上查看说明";
        }
        else
        {
            BtnHelpToggle.Background = null;
            BtnHelpToggle.Foreground = new SolidColorBrush(Color.FromRgb(0x00, 0x66, 0xCC));
            BtnHelpToggle.ToolTip = "点击开启/关闭帮助模式";
            HelpTooltipBehavior.CloseAllPopups();
        }
    }

    private void BtnScan_Click(object sender, RoutedEventArgs e)
    {
        if (!GmeNative.GME_IsAttached())
        {
            MessageBox.Show("请先打开并附加进程", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        EnsureScanComboNewScanPhase();
        var mode = GetSelectedNewScanMode();
        _lastNewScanMode = mode;

        if (IsAobScanSelected())
        {
            var pattern = TxtScanValue.Text.Trim();
            if (string.IsNullOrWhiteSpace(pattern))
            {
                MessageBox.Show("请输入 AOB 特征码，如 48 8B ?? 90", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            GmeNative.GME_ResetScanResults();
            if (AobScanCacheService.TryGetHits(pattern, null, out var cached) && cached.Count > 0)
            {
                ClearAiHighlights();
                ApplyAobHitsToFound(cached);
                ScanProgress.Value = 100;
                TxtScanStatus.Text = $"AOB 命中 {cached.Count} 处（缓存）";
                SetScanButtonsEnabled(true);
                return;
            }
            if (!PointerScanService.StartAobScan(pattern))
            {
                ShowError("AOB 扫描启动失败: " + GmeNative.GetLastError());
                return;
            }
            _lastAobScanPattern = pattern;
            ClearAiHighlights();
            _aobScanPending = true;
            BeginBackgroundWork("AOB 扫描中…");
            return;
        }

        var type = GetSelectedValueType();
        byte[] valueBytes;

        if (mode == GmeScanMode.Fuzzy)
        {
            if (type is GmeValueType.Utf8 or GmeValueType.Utf16)
            {
                MessageBox.Show("字符串类型不支持模糊扫描", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
            valueBytes = new byte[GmeNative.GME_GetValueTypeSize(GetParseValueType(type))];
        }
        else if (!TryGetScanValueBytes(out valueBytes, out type))
            return;

        if (type is GmeValueType.Utf8 or GmeValueType.Utf16)
        {
            if (mode != GmeScanMode.Exact)
            {
                MessageBox.Show("字符串扫描仅支持精确模式", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }
        }
        else if (type == GmeValueType.All && mode != GmeScanMode.Fuzzy)
        {
            var warn = MessageBox.Show(
                "类型「全部」会同时按多种数值类型搜索，结果多且慢。\n整数金币/血量建议选 4 字节或 Float。\n仍要继续？",
                "扫描提示", MessageBoxButton.YesNo, MessageBoxImage.Question);
            if (warn != MessageBoxResult.Yes) return;
        }

        if (!GmeNative.GME_StartScan(mode, type, valueBytes, (uint)valueBytes.Length, 0,
                GetScanFlagsForValue(type, TxtScanValue.Text.Trim())))
        {
            ShowError("扫描启动失败: " + GmeNative.GetLastError());
            return;
        }
        ClearAiHighlights();
        BeginBackgroundWork("扫描中...");
    }

    private void BtnNextScan_Click(object sender, RoutedEventArgs e)
    {
        if (!GmeNative.GME_IsAttached()) { MessageBox.Show("请先附加进程"); return; }

        if (!GmeNative.GME_GetLastScanMode(out var lastMode))
            lastMode = GmeScanMode.Exact;

        var filter = GetSelectedFuzzyFilter();
        var type = GetSelectedValueType();

        if (lastMode == GmeScanMode.Fuzzy)
        {
            if (filter == GmeFuzzyFilter.All)
            {
                if (!GmeNative.GME_NextScanEx(filter, type, Array.Empty<byte>(), 0, 0))
                {
                    ShowError("恢复全部失败: " + GmeNative.GetLastError());
                    return;
                }
                TxtScanStatus.Text = "已恢复首次扫描的全部结果";
                LoadScanResults();
                return;
            }

            if (!GmeNative.GME_NextScanEx(filter, type, Array.Empty<byte>(), 0, 0))
            {
                ShowError("下一扫失败: " + GmeNative.GetLastError());
                return;
            }
            BeginBackgroundWork("模糊过滤中...");
            return;
        }

        if (!TryGetScanValueBytes(out var valueBytes, out _))
            return;

        if (!GmeNative.GME_NextScanEx(GmeFuzzyFilter.Changed, type, valueBytes, (uint)valueBytes.Length,
                GetScanFlagsForValue(type, TxtScanValue.Text.Trim())))
        {
            ShowError("下一扫失败: " + GmeNative.GetLastError());
            return;
        }
        BeginBackgroundWork($"精确下一扫：匹配数值 {TxtScanValue.Text.Trim()}");
    }

    private void BtnUndoScan_Click(object sender, RoutedEventArgs e)
    {
        if (!GmeNative.GME_IsAttached()) { MessageBox.Show("请先附加进程"); return; }
        if (!GmeNative.GME_UndoScan())
        {
            ShowError("撤销失败: " + GmeNative.GetLastError());
            return;
        }
        TxtScanStatus.Text = "已撤销到上一次扫描结果";
        LoadScanResults();
    }

    private void BtnEncScan_Click(object sender, RoutedEventArgs e)
    {
        if (!GmeNative.GME_IsAttached()) { MessageBox.Show("请先附加进程"); return; }
        if (!TryGetScanValueBytes(out var valueBytes, out var type))
            return;

        if (!GmeNative.GME_StartScan(GmeScanMode.Encrypted, type, valueBytes, (uint)valueBytes.Length, 0,
                GetScanFlagsForValue(type, TxtScanValue.Text.Trim())))
        {
            ShowError("加密扫描失败: " + GmeNative.GetLastError());
            return;
        }
        BeginBackgroundWork("加密扫描中...");
    }

    private void BtnCancelScan_Click(object sender, RoutedEventArgs e)
    {
        GmeNative.GME_CancelScan();
        GmeNative.GME_CancelAobScan();
        _aobScanPending = false;
        _scanTimer.Stop();
        SetScanButtonsEnabled(true);
        ScanProgress.Value = 0;
        TxtScanStatus.Text = "已取消";
    }

    private void ScanTimer_Tick(object? sender, EventArgs e)
    {
        if (_aobScanPending)
        {
            if (GmeNative.GME_IsAobScanRunning())
            {
                if (GmeNative.GME_GetAobScanProgress(out var p))
                    ScanProgress.Value = Math.Clamp(p * 100, 0, 100);
                return;
            }

            _aobScanPending = false;
            _scanTimer.Stop();
            ScanProgress.Value = 100;
            LoadAobResults();
            return;
        }

        if (GmeNative.GME_IsScanRunning())
        {
            if (GmeNative.GME_GetScanProgress(out var p))
                ScanProgress.Value = Math.Clamp(p * 100, 0, 100);
            return;
        }

        _scanTimer.Stop();
        ScanProgress.Value = 100;
        LoadScanResults();
    }

    private static ScanResultItem CreateScanResultItem(GmeScanResult r) => new()
    {
        Address = r.Address,
        AddressHex = $"0x{r.Address:X}",
        ValueText = GmeNative.FormatValue(r),
        TypeText = GmeNative.FormatValueType(r.ValueType),
        ModuleName = string.IsNullOrEmpty(r.ModuleName) ? "-" : r.ModuleName,
        ModuleOffsetHex = r.ModuleOffset > 0 ? $"+0x{r.ModuleOffset:X}" : "",
        Note = r.Note,
        Raw = r
    };

    private void LoadAobResults()
    {
        if (_loadingResults) return;
        _loadingResults = true;
        TxtScanStatus.Text = "正在加载 AOB 结果…";
        var patternForCache = _lastAobScanPattern;

        Task.Run(() =>
        {
            if (!GmeNative.GME_GetAobResultCount(out var count))
            {
                Dispatcher.Invoke(() =>
                {
                    SetScanButtonsEnabled(true);
                    _loadingResults = false;
                    TxtScanStatus.Text = "AOB 结果加载失败";
                });
                return;
            }

            var displayCount = Math.Min(count, (uint)MaxDisplayResults);
            var items = new List<ScanResultItem>((int)displayCount);
            var hits = new List<AobHitInfo>((int)displayCount);
            for (uint i = 0; i < displayCount; i++)
            {
                if (!GmeNative.GME_GetAobResult(i, out var hit)) continue;
                hits.Add(new AobHitInfo
                {
                    Address = hit.Address,
                    ModuleName = hit.ModuleName ?? "",
                    ModuleOffset = hit.ModuleOffset
                });
                items.Add(new ScanResultItem
                {
                    Address = hit.Address,
                    AddressHex = $"0x{hit.Address:X}",
                    ValueText = "-",
                    TypeText = "AOB",
                    ModuleName = string.IsNullOrEmpty(hit.ModuleName) ? "-" : hit.ModuleName,
                    ModuleOffsetHex = hit.ModuleOffset > 0 ? $"+0x{hit.ModuleOffset:X}" : "",
                    Note = "AOB hit",
                    Raw = new GmeScanResult
                    {
                        Address = hit.Address,
                        ValueType = GmeValueType.Int32,
                        ModuleName = hit.ModuleName ?? "",
                        ModuleOffset = hit.ModuleOffset,
                        Note = "AOB hit"
                    }
                });
            }

            var statusText = count > MaxDisplayResults
                ? $"AOB: {displayCount} / 共 {count} 条"
                : $"AOB 完成，共 {count} 条";

            if (!string.IsNullOrWhiteSpace(patternForCache))
                AobScanCacheService.StoreHits(patternForCache, null, hits);

            Dispatcher.Invoke(() =>
            {
                _foundResults.Clear();
                foreach (var item in items)
                    _foundResults.Add(item);
                TxtFoundCount.Text = count > MaxDisplayResults ? $"{displayCount} / {count}" : items.Count.ToString();
                TxtScanStatus.Text = statusText;
                ScanProgress.Value = 100;
                SetScanButtonsEnabled(true);
                UpdateUndoButtonState();
                _loadingResults = false;
            });
        });
    }

    private void ApplyAobHitsToFound(IReadOnlyList<AobHitInfo> hits)
    {
        _foundResults.Clear();
        foreach (var hit in hits.Take(MaxDisplayResults))
        {
            _foundResults.Add(new ScanResultItem
            {
                Address = hit.Address,
                AddressHex = $"0x{hit.Address:X}",
                ValueText = "-",
                TypeText = "AOB",
                ModuleName = string.IsNullOrEmpty(hit.ModuleName) ? "-" : hit.ModuleName,
                ModuleOffsetHex = hit.ModuleOffset > 0 ? $"+0x{hit.ModuleOffset:X}" : "",
                Note = "AOB hit",
                Raw = new GmeScanResult
                {
                    Address = hit.Address,
                    ValueType = GmeValueType.Int32,
                    ModuleName = hit.ModuleName ?? "",
                    ModuleOffset = hit.ModuleOffset,
                    Note = "AOB hit"
                }
            });
        }
        TxtFoundCount.Text = hits.Count > MaxDisplayResults
            ? $"{Math.Min(hits.Count, MaxDisplayResults)} / {hits.Count}"
            : hits.Count.ToString();
        UpdateUndoButtonState();
    }

    private void LoadScanResults()
    {
        if (_loadingResults) return;
        _loadingResults = true;
        TxtScanStatus.Text = "正在加载结果…";

        Task.Run(() =>
        {
            if (!GmeNative.GME_GetScanResultCount(out var count))
            {
                Dispatcher.Invoke(() =>
                {
                    SetScanButtonsEnabled(true);
                    _loadingResults = false;
                    TxtScanStatus.Text = "加载结果失败";
                });
                return;
            }

            var displayCount = Math.Min(count, (uint)MaxDisplayResults);
            var statusText = count > MaxDisplayResults
                ? $"Found: {displayCount} / 共 {count} 条（显示上限 {MaxDisplayResults}）"
                : $"完成，共 {count} 条";

            var firstBatch = Math.Min(displayCount, (uint)InitialResultBatchSize);
            var initial = new List<ScanResultItem>((int)firstBatch);
            for (uint i = 0; i < firstBatch; i++)
            {
                if (!GmeNative.GME_GetScanResult(i, out var r)) continue;
                initial.Add(CreateScanResultItem(r));
            }

            Dispatcher.Invoke(() =>
            {
                _foundResults.Clear();
                foreach (var item in initial)
                    _foundResults.Add(item);
                TxtFoundCount.Text = count > MaxDisplayResults
                    ? $"{displayCount} / {count}"
                    : initial.Count.ToString();
                TxtScanStatus.Text = displayCount > firstBatch
                    ? $"已显示 {initial.Count} / {displayCount} 条…"
                    : statusText;
                ScanProgress.Value = 100;
            });

            if (displayCount <= firstBatch)
            {
                Dispatcher.Invoke(() =>
                {
                    SetScanButtonsEnabled(true);
                    UpdateUndoButtonState();
                    UpdateScanComboForState();
                    TxtScanStatus.Text = statusText;
                    _loadingResults = false;
                    RecordScanHistory(count);
                });
                return;
            }

            for (uint i = firstBatch; i < displayCount; i += ResultAppendBatchSize)
            {
                var batchEnd = Math.Min(i + ResultAppendBatchSize, displayCount);
                var batch = new List<ScanResultItem>((int)(batchEnd - i));
                for (uint j = i; j < batchEnd; j++)
                {
                    if (!GmeNative.GME_GetScanResult(j, out var r)) continue;
                    batch.Add(CreateScanResultItem(r));
                }

                var loaded = batchEnd;
                Dispatcher.Invoke(() =>
                {
                    foreach (var item in batch)
                        _foundResults.Add(item);
                    TxtFoundCount.Text = count > MaxDisplayResults
                        ? $"{displayCount} / {count}"
                        : _foundResults.Count.ToString();
                    TxtScanStatus.Text = loaded < displayCount
                        ? $"已显示 {loaded} / {displayCount} 条…"
                        : statusText;
                });
            }

            Dispatcher.Invoke(() =>
            {
                SetScanButtonsEnabled(true);
                UpdateUndoButtonState();
                UpdateScanComboForState();
                TxtScanStatus.Text = statusText;
                _loadingResults = false;
                RecordScanHistory(count);
            });
        });
    }

    private void RecordScanHistory(uint resultCount)
    {
        var proc = GetAttachedProcess();
        if (proc == null || string.IsNullOrWhiteSpace(proc.Name)) return;
        var mode = GmeScanMode.Exact;
        if (GmeNative.GME_GetLastScanMode(out var m))
            mode = m;
        var type = GetSelectedValueType();
        var value = TxtScanValue.Text.Trim();
        var flags = GetScanFlagsForValue(type, value);
        GameDataStore.RecordScanHistory(proc.Name, new ScanHistoryEntry
        {
            Mode = mode.ToString(),
            ValueType = type.ToString(),
            Value = value,
            Flags = flags,
            ResultCount = resultCount
        });
    }

    private void BtnAddToList_Click(object sender, RoutedEventArgs e) => AddSelectedResultsToAddressList();

    private void BtnImportAddress_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new ImportAddressDialog { Owner = this };
        if (dlg.ShowDialog() != true) return;

        string ReadValue(ulong addr, GmeValueType type) =>
            GmeNative.GME_IsAttached() ? ReadValueText(addr, type) : "";

        var added = AddressImportHelper.MergeIntoList(_addressList, dlg.ParsedEntries, ReadValue);
        if (added == 0)
        {
            MessageBox.Show("该地址与类型已在列表中，或未导入。", "提示",
                MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        SaveAddressListToStorage();
        TxtStatus.Text = "已导入 1 条地址";
    }

    private void BtnSendAddressToAi_Click(object sender, RoutedEventArgs e)
    {
        if (GridAddressList.SelectedItem is not AddressListItem item)
        {
            MessageBox.Show("请先在地址列表中选择一行。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        SendAddressToAi(item);
    }

    private void SendAddressToAi(AddressListItem item)
    {
        OpenAiChatForAddress(item.Address, item.ValueType, item.Description);
    }

    private async Task SaveAddressToModAsync(AddressListItem item)
    {
        var proc = GetAttachedProcess();
        if (proc == null)
        {
            MessageBox.Show("请先附加目标游戏进程。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        var profileHint = ResolveModifierProfile(proc.Name);
        var dlg = new SaveToModDialog(item, profileHint) { Owner = this };
        if (dlg.ShowDialog() != true || dlg.Result == null) return;

        try
        {
            SavedGameProfile profile;
            if (dlg.Result.RunPointerScan)
            {
                TxtStatus.Text = "正在 pointer 扫描…";
                profile = await SaveToModService.SaveToProfileAsync(this, dlg.Result, proc.Name, proc.WindowTitle, proc.Path)
                    .ConfigureAwait(true);
            }
            else
            {
                profile = SaveToModService.SaveToProfile(this, dlg.Result, proc.Name, proc.WindowTitle, proc.Path);
            }
            TxtStatus.Text = $"已保存「{ModNameHelper.GetDisplayLabel(dlg.Result.Name)}」到修改器";
            OpenGameModifierPage(profile);
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "保存失败", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void AddSelectedResultsToAddressList()
    {
        if (GridResults.SelectedItems.Count == 0)
        {
            MessageBox.Show("请先在 Found 列表中选择一行或多行");
            return;
        }

        var items = GridResults.SelectedItems.Cast<object>().OfType<ScanResultItem>();
        var added = MergeScanResultsIntoAddressList(items);
        if (added == 0)
            MessageBox.Show("所选地址已在地址列表中");
    }

    public int MergeScanResultsIntoAddressList(IEnumerable<ScanResultItem> items)
    {
        var added = 0;
        foreach (var item in items)
        {
            if (_addressList.Any(a => a.Address == item.Address && a.ValueType == item.Raw.ValueType))
                continue;
            _addressList.Add(AddressListItem.FromScanResult(
                item.Address, item.Raw.ValueType, item.ValueText, item.Note));
            added++;
        }

        if (added > 0)
        {
            SaveAddressListToStorage();
            TxtStatus.Text = $"已加入地址列表 {added} 项";
        }
        return added;
    }

    public int MergeParsedAddressesIntoAddressList(IEnumerable<ParsedAddressEntry> entries, bool confirmIfMultiple = false)
    {
        var list = entries.ToList();
        if (list.Count == 0) return 0;

        if (confirmIfMultiple && list.Count > 1)
        {
            var ans = MessageBox.Show(
                $"将加入 {list.Count} 个地址到地址列表，继续？",
                "加入地址列表",
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (ans != MessageBoxResult.Yes) return 0;
        }

        var added = 0;
        foreach (var entry in list)
        {
            if (_addressList.Any(a => a.Address == entry.Address && a.ValueType == entry.ValueType))
                continue;

            var valueText = entry.ValueText;
            if (string.IsNullOrWhiteSpace(valueText) && GmeNative.GME_IsAttached())
                valueText = ReadValueText(entry.Address, entry.ValueType);

            _addressList.Add(new AddressListItem
            {
                Address = entry.Address,
                ValueType = entry.ValueType,
                ValueText = valueText,
                Description = entry.Description
            });
            added++;
        }

        if (added > 0)
        {
            SaveAddressListToStorage();
            TxtStatus.Text = $"已加入地址列表 {added} 项";
        }
        return added;
    }

    private void FoundAddToAddressList_Click(object sender, RoutedEventArgs e) => AddSelectedResultsToAddressList();

    private void GridResults_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _foundDragPending = false;
        _foundDragItem = null;
        if (GridResults.SelectedItem is not ScanResultItem item) return;
        _foundDragStart = e.GetPosition(GridResults);
        _foundDragItem = item;
        _foundDragPending = true;
    }

    private void GridResults_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_foundDragPending || _foundDragItem == null) return;
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            _foundDragPending = false;
            return;
        }
        var pos = e.GetPosition(GridResults);
        if (Math.Abs(pos.X - _foundDragStart.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(pos.Y - _foundDragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;
        _foundDragPending = false;
        FoundDragDrop.StartDrag(GridResults, _foundDragItem);
    }

    private void AddressListPanel_DragOver(object sender, DragEventArgs e)
    {
        if (FoundDragDrop.TryGetPayload(e.Data, out _) || AddressListDragDrop.TryGetPayload(e.Data, out _))
        {
            e.Effects = DragDropEffects.Copy;
            e.Handled = true;
            AddressListPanel.BorderBrush = new SolidColorBrush(Color.FromRgb(0x42, 0xA5, 0xF5));
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
    }

    private void AddressListPanel_DragLeave(object sender, DragEventArgs e)
    {
        AddressListPanel.BorderBrush = new SolidColorBrush(Color.FromRgb(0xAC, 0xA8, 0x99));
    }

    private void AddressListPanel_Drop(object sender, DragEventArgs e)
    {
        AddressListPanel_DragLeave(sender, e);
        if (FoundDragDrop.TryGetPayload(e.Data, out var foundItem))
        {
            MergeScanResultsIntoAddressList([foundItem]);
            return;
        }
        if (AddressListDragDrop.TryGetPayload(e.Data, out var listItem))
        {
            var existing = _addressList.FirstOrDefault(a => a.Address == listItem.Address);
            if (existing != null)
            {
                MergeParsedAddressesIntoAddressList([
                    new ParsedAddressEntry(existing.Address, existing.ValueType, existing.ValueText, existing.Description)
                ]);
            }
            else
            {
                MergeParsedAddressesIntoAddressList([
                    new ParsedAddressEntry(listItem.Address, listItem.ValueType, listItem.ValueText, listItem.Description)
                ]);
            }
        }
    }

    private void EditAddressListValues(IReadOnlyList<AddressListItem> items)
    {
        if (items.Count == 0) return;
        var dlg = new AddressValueEditDialog(items) { Owner = this };
        if (dlg.ShowDialog() != true) return;

        var ok = 0;
        var fail = 0;
        var errors = new List<string>();
        foreach (var item in items)
        {
            item.ValueText = dlg.NewValue;
            if (TryApplyAddressListItem(item, out var error))
                ok++;
            else
            {
                fail++;
                errors.Add($"{item.AddressHex}: {error}");
            }
        }

        SaveAddressListToStorage();
        if (items.Count == 1)
        {
            if (fail == 0)
                TxtStatus.Text = $"已写入 {items[0].AddressHex} = {dlg.NewValue}";
            else
                ShowError("写入失败: " + errors[0]);
            return;
        }

        var title = fail == 0 ? "批量修改完成" : "批量修改部分失败";
        var body = fail == 0
            ? $"成功写入 {ok} 项。"
            : $"成功 {ok} 项，失败 {fail} 项。\n" + string.Join("\n", errors.Take(8));
        MessageBox.Show(body, title, MessageBoxButton.OK,
            fail == 0 ? MessageBoxImage.Information : MessageBoxImage.Warning);
        TxtStatus.Text = $"地址列表修改：成功 {ok}，失败 {fail}";
    }

    private void GridAddressList_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        var row = FindVisualParent<DataGridRow>(e.OriginalSource as DependencyObject);
        if (row?.Item is AddressListItem item)
        {
            _addressListContextItem = item;
            if (!GridAddressList.SelectedItems.Contains(item))
                GridAddressList.SelectedItem = item;
        }
        else
        {
            _addressListContextItem = null;
        }
    }

    private void GridAddressList_ContextMenuOpening(object sender, ContextMenuEventArgs e)
    {
        var selected = GetSelectedAddressListItems();
        var hasSelection = selected.Count > 0;
        var attached = GmeNative.GME_IsAttached();
        var contextItem = _addressListContextItem ?? selected.FirstOrDefault();

        if (!hasSelection)
        {
            e.Handled = true;
            return;
        }

        AddrCtxEditValue.IsEnabled = hasSelection;
        AddrCtxApplyMemory.IsEnabled = attached && hasSelection;
        AddrCtxRefreshValue.IsEnabled = attached && hasSelection;
        AddrCtxMemoryView.IsEnabled = contextItem != null;
        AddrCtxCopyAddress.IsEnabled = contextItem != null;
        AddrCtxCopyLine.IsEnabled = contextItem != null;
        AddrCtxAskAi.IsEnabled = contextItem != null;
        AddrCtxAskWhy.IsEnabled = contextItem != null;
        AddrCtxFillAi.IsEnabled = contextItem != null;
        AddrCtxSaveMod.IsEnabled = contextItem != null;
        AddrCtxAskStable.IsEnabled = contextItem != null;
        AddrCtxDelete.IsEnabled = hasSelection;
    }

    private List<AddressListItem> GetSelectedAddressListItems() =>
        GridAddressList.SelectedItems.Cast<object>().OfType<AddressListItem>().ToList();

    private AddressListItem? GetAddressListContextItem() =>
        _addressListContextItem ?? GridAddressList.SelectedItem as AddressListItem;

    private void AddrCtxEditValue_Click(object sender, RoutedEventArgs e) =>
        EditAddressListValues(GetSelectedAddressListItems());

    private void AddrCtxApplyMemory_Click(object sender, RoutedEventArgs e) =>
        ApplySelectedAddressListToMemory(openMemoryView: false);

    private void AddrCtxRefreshValue_Click(object sender, RoutedEventArgs e)
    {
        var selected = GetSelectedAddressListItems();
        if (selected.Count == 0) return;
        if (!GmeNative.GME_IsAttached())
        {
            MessageBox.Show("请先附加进程。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        foreach (var item in selected)
            item.ValueText = ValueRefreshService.ReadValueText(item.Address, item.ValueType);
        SaveAddressListToStorage();
        TxtStatus.Text = $"已从内存刷新 {selected.Count} 项";
    }

    private void AddrCtxMemoryView_Click(object sender, RoutedEventArgs e)
    {
        if (GetAddressListContextItem() is not { } item) return;
        OpenMemoryViewAt(item.Address);
    }

    private void AddrCtxCopyAddress_Click(object sender, RoutedEventArgs e)
    {
        if (GetAddressListContextItem() is not { } item) return;
        Clipboard.SetText(item.AddressHex);
        TxtStatus.Text = $"已复制 {item.AddressHex}";
    }

    private void AddrCtxCopyLine_Click(object sender, RoutedEventArgs e)
    {
        if (GetAddressListContextItem() is not { } item) return;
        Clipboard.SetText($"{item.AddressHex} {item.ValueType}={item.ValueText}");
        TxtStatus.Text = "已复制地址与数值";
    }

    private void AddrCtxAskAi_Click(object sender, RoutedEventArgs e)
    {
        if (GetAddressListContextItem() is not { } item) return;
        SendAddressToAi(item);
    }

    private void AddrCtxAskWhy_Click(object sender, RoutedEventArgs e)
    {
        if (GetAddressListContextItem() is not { } item) return;
        SetAiPanelVisible(true);
        AiPanel.AskDiagnoseWriteFailure(item);
    }

    private void AddrCtxFillAi_Click(object sender, RoutedEventArgs e)
    {
        if (GetAddressListContextItem() is not { } item) return;
        SetAiPanelVisible(true);
        AiPanel.AttachAddressContext(item);
        AiPanel.FocusInput();
        TxtStatus.Text = "已填入 AI 输入框";
    }

    private async void AddrCtxSaveMod_Click(object sender, RoutedEventArgs e)
    {
        if (GetAddressListContextItem() is not { } item) return;
        await SaveAddressToModAsync(item).ConfigureAwait(true);
    }

    private void AddrCtxAskStable_Click(object sender, RoutedEventArgs e)
    {
        if (GetAddressListContextItem() is not { } item) return;
        SetAiPanelVisible(true);
        AiPanel.AskRecommendStableMod(item);
    }

    private void AddrCtxDelete_Click(object sender, RoutedEventArgs e) =>
        RemoveSelectedFromAddressList();

    private void ApplySelectedAddressListToMemory(bool openMemoryView)
    {
        var selected = GetSelectedAddressListItems();
        if (selected.Count == 0)
        {
            MessageBox.Show("请先在地址列表中选择一行。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        if (!GmeNative.GME_IsAttached())
        {
            MessageBox.Show("请先附加进程。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        if (selected.Count == 1 && openMemoryView)
        {
            ApplyAddressListItem(selected[0], openMemoryView: true);
            return;
        }

        var ok = 0;
        var fail = 0;
        var errors = new List<string>();
        foreach (var item in selected)
        {
            if (TryApplyAddressListItem(item, out var error))
                ok++;
            else
            {
                fail++;
                errors.Add($"{item.AddressHex}: {error}");
            }
        }

        if (selected.Count == 1 && fail == 1)
        {
            ShowError("写入失败: " + errors[0]);
            return;
        }

        if (fail == 0)
            TxtStatus.Text = $"已写入 {ok} 项";
        else
        {
            var body = $"成功 {ok} 项，失败 {fail} 项。\n" + string.Join("\n", errors.Take(8));
            MessageBox.Show(body, "应用完成（部分失败）", MessageBoxButton.OK, MessageBoxImage.Warning);
            TxtStatus.Text = $"地址列表应用：成功 {ok}，失败 {fail}";
        }
    }

    private static T? FindVisualParent<T>(DependencyObject? child) where T : DependencyObject
    {
        while (child != null)
        {
            if (child is T match)
                return match;
            child = VisualTreeHelper.GetParent(child);
        }
        return null;
    }

    private void GridAddressList_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _addressDragPending = false;
        _addressDragItem = null;

        if (e.OriginalSource is DependencyObject source)
        {
            var cell = FindVisualParent<DataGridCell>(source);
            if (cell?.Column?.Header?.ToString() == "锁定" && cell.DataContext is AddressListItem lockItem)
            {
                lockItem.IsLocked = !lockItem.IsLocked;
                if (lockItem.IsLocked)
                    AddressListWriteHelper.TryApply(lockItem, out _);
                SaveAddressListToStorage();
                e.Handled = true;
                return;
            }
        }

        if (GridAddressList.SelectedItem is not AddressListItem item) return;
        if (!IsAddressListValueColumnClick(e, GridAddressList)) return;
        _addressDragStart = e.GetPosition(GridAddressList);
        _addressDragItem = item;
        _addressDragPending = true;
    }

    private static bool IsAddressListValueColumnClick(MouseButtonEventArgs e, DataGrid grid)
    {
        if (e.OriginalSource is not DependencyObject source) return false;
        var cell = FindVisualParent<DataGridCell>(source);
        if (cell?.Column == null) return false;
        return grid.Columns.IndexOf(cell.Column) == 3;
    }

    private void GridAddressList_MouseMove(object sender, MouseEventArgs e)
    {
        if (!_addressDragPending || _addressDragItem == null) return;
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            _addressDragPending = false;
            return;
        }
        var pos = e.GetPosition(GridAddressList);
        if (Math.Abs(pos.X - _addressDragStart.X) < SystemParameters.MinimumHorizontalDragDistance
            && Math.Abs(pos.Y - _addressDragStart.Y) < SystemParameters.MinimumVerticalDragDistance)
            return;
        _addressDragPending = false;
        AddressListDragDrop.StartDrag(GridAddressList, _addressDragItem);
    }

    private void GridAddressList_PreviewMouseDoubleClick(object sender, MouseButtonEventArgs e) =>
        DataGridEditHelper.HandlePreviewMouseDoubleClick(GridAddressList, e, OpenMemoryViewAt, EditAddressListValues);

    private void GridResults_PreviewMouseDoubleClick(object sender, MouseButtonEventArgs e) =>
        DataGridEditHelper.HandlePreviewMouseDoubleClick(GridResults, e, OpenMemoryViewAt);

    private void BtnSelectAllAddressList_Click(object sender, RoutedEventArgs e)
    {
        if (_addressList.Count == 0) return;
        GridAddressList.SelectAll();
    }

    private void ApplyAddressListItem(AddressListItem item, bool openMemoryView)
    {
        if (!TryApplyAddressListItem(item, out var error))
        {
            ShowError("写入失败: " + error);
            return;
        }
        if (openMemoryView)
            OpenMemoryViewAt(item.Address);
    }

    private static bool TryApplyAddressListItem(AddressListItem item, out string error) =>
        AddressListWriteHelper.TryApply(item, out error);

    private void BtnRemoveFromList_Click(object sender, RoutedEventArgs e) =>
        RemoveSelectedFromAddressList();

    private void RemoveSelectedFromAddressList()
    {
        var toRemove = GetSelectedAddressListItems();
        if (toRemove.Count == 0)
        {
            MessageBox.Show("请先选择要删除的地址");
            return;
        }
        foreach (var item in toRemove)
            _addressList.Remove(item);
        SaveAddressListToStorage();
    }

    private void BtnClearAddressList_Click(object sender, RoutedEventArgs e)
    {
        if (_addressList.Count == 0) return;
        if (MessageBox.Show("确定清空地址列表？", "确认", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        ClearAddressList();
    }

    private void GridAddressList_BeginningEdit(object sender, DataGridBeginningEditEventArgs e) =>
        _valueRefreshService.Pause();

    private void GridAddressList_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e)
    {
        _valueRefreshService.Resume();
        if (e.EditAction != DataGridEditAction.Commit || e.Row.Item is not AddressListItem item) return;
        var applyLock = item.IsLocked;
        Dispatcher.BeginInvoke(() =>
        {
            SaveAddressListToStorage();
            if (applyLock)
                AddressListWriteHelper.TryApply(item, out _);
        });
    }

    private void GridResults_BeginningEdit(object sender, DataGridBeginningEditEventArgs e) =>
        _valueRefreshService.Pause();

    private void GridResults_CellEditEnding(object sender, DataGridCellEditEndingEventArgs e) =>
        _valueRefreshService.Resume();

    private void ShowError(string msg) => ShowEngineError(msg, msg);
}

internal static class NativeMethods
{
    [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    internal static extern IntPtr LoadLibrary(string lpFileName);
}
