using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using GameMemTool.Controls;
using GameMemTool.Models;
using GameMemTool.Native;
using GameMemTool.Services;

namespace GameMemTool.Windows;

public partial class GameModifierPageWindow : Window
{
    private readonly MainWindow _main;
    private SavedGameProfile _profile;
    private readonly ObservableCollection<ModDisplayItem> _mods = [];
    private ICollectionView? _modsView;
    private bool _loading;
    private int _applyGeneration;

    public GameModifierPageWindow(MainWindow main, SavedGameProfile profile)
    {
        _main = main;
        _profile = profile;
        InitializeComponent();
        Title = profile.DisplayName;
        TxtTitle.Text = profile.DisplayName;
        ReloadMods();
        ReloadModPacks();
        UpdateAttachHint();
    }

    public string ProfileId => _profile.Id;

    public void RefreshProfile(SavedGameProfile profile)
    {
        _profile = profile;
        Title = profile.DisplayName;
        TxtTitle.Text = profile.DisplayName;
        ReloadMods();
        ReloadModPacks();
        UpdateAttachHint();
    }

    public void SetStatusForMod(GameModEntry mod)
    {
        var label = ModNameHelper.GetDisplayLabel(mod.Name);
        if (!mod.Enabled)
            TxtStatus.Text = $"{label} 已关闭";
        else if (mod.IsAnyHookMod)
            TxtStatus.Text = $"{label} 收入 ×{mod.Multiplier} Hook 已开启";
        else if (mod.IsToggleMod)
            TxtStatus.Text = $"{label} 已开启";
        else
            TxtStatus.Text = $"{label} → {mod.TargetValue} 已生效";
    }

    public void SetFreezeWarning(string message) => TxtStatus.Text = message;

    public void UpdateAttachHint()
    {
        var proc = _main.GetAttachedProcess();
        if (proc == null)
        {
            AttachHintBorder.Visibility = Visibility.Visible;
            TxtAttachHint.Text = $"未附加进程（目标: {_profile.ProcessName}）";
            return;
        }
        if (!string.Equals(proc.Name, _profile.ProcessName, StringComparison.OrdinalIgnoreCase))
        {
            AttachHintBorder.Visibility = Visibility.Visible;
            TxtAttachHint.Text = $"当前附加「{proc.Name}」，与本页目标「{_profile.ProcessName}」不一致";
            return;
        }
        AttachHintBorder.Visibility = Visibility.Collapsed;
    }

    private void ReloadMods()
    {
        _loading = true;
        _profile.Mods ??= [];
        if (ModHotkeyDefaults.EnsureDefaults(_profile.Mods))
        {
            var all = SavedGameStorage.LoadAll();
            var idx = all.FindIndex(g => g.Id == _profile.Id);
            if (idx >= 0)
                all[idx] = _profile;
            else
                all.Add(_profile);
            SavedGameStorage.SaveAll(all);
            _main.ReloadModHotkeys();
        }

        _mods.Clear();
        foreach (var m in _profile.Mods)
            _mods.Add(ModDisplayItem.From(m));

        _modsView = CollectionViewSource.GetDefaultView(_mods);
        _modsView.GroupDescriptions.Clear();
        _modsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(ModDisplayItem.DisplayCategory)));
        _modsView.SortDescriptions.Clear();
        _modsView.SortDescriptions.Add(new SortDescription(nameof(ModDisplayItem.DisplayCategory), ListSortDirection.Ascending));
        _modsView.SortDescriptions.Add(new SortDescription(nameof(ModDisplayItem.DisplayLabel), ListSortDirection.Ascending));
        ItemsMods.ItemsSource = _modsView;

        _loading = false;
    }

    private void Window_Loaded(object sender, RoutedEventArgs e)
    {
        _main.SetActiveModifierProfile(_profile.Id);
        SilentApplyEnabled();
    }

    private void SilentApplyEnabled()
    {
        var enabled = _profile.Mods.Where(m => m.Enabled).ToList();
        if (enabled.Count == 0) return;

        var hooks = enabled.Count(m => m.IsAnyHookMod);
        var continuous = enabled.Count(m => !m.IsAnyHookMod && m.ContinuousApply);
        if (hooks > 0 && continuous > 0)
            TxtStatus.Text = $"已启用 {continuous} 项持续写入（后台）；{hooks} 项 Hook 需手动勾选并确认";
        else if (hooks > 0)
            TxtStatus.Text = $"已启用 {hooks} 项 Hook，勾选时将弹出确认（不会自动注入）";
        else if (continuous > 0)
            TxtStatus.Text = $"已启用 {continuous} 项持续写入，将在后台自动生效";
        else
            TxtStatus.Text = $"已启用 {enabled.Count} 项，勾选时将应用";
    }

    private bool CanApplyToProcess()
    {
        if (!GmeNative.GME_IsAttached()) return false;
        var proc = _main.GetAttachedProcess();
        return proc != null &&
               string.Equals(proc.Name, _profile.ProcessName, StringComparison.OrdinalIgnoreCase);
    }

    private void Persist(bool reloadHotkeys = true)
    {
        if (_loading) return;
        _profile.Mods = _mods.Select(m => m.ToEntry()).ToList();
        var all = SavedGameStorage.LoadAll();
        var idx = all.FindIndex(g => g.Id == _profile.Id);
        if (idx >= 0)
            all[idx] = _profile;
        else
            all.Add(_profile);
        SavedGameStorage.SaveAll(all);
        if (reloadHotkeys)
        {
            _main.ReloadModHotkeys();
            _main.NotifyModFreeze(_profile.Id);
        }
        _main.NotifyModifierPagesChanged(_profile.Id);
    }

    private static string LabelOf(ModDisplayItem mod) => mod.DisplayLabel;

    private void ModEnabled_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading || sender is not FrameworkElement { DataContext: ModDisplayItem mod }) return;
        Persist();
        _ = TryApplyModAsync(mod, showDisabled: true);
    }

    private void ModRow_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount != 2 || sender is not FrameworkElement fe || fe.DataContext is not ModDisplayItem mod)
            return;
        e.Handled = true;
        OpenEditDialog(mod);
    }

    private void ModRow_PreviewMouseRightButtonDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is not FrameworkElement fe || fe.DataContext is not ModDisplayItem mod) return;

        var menu = new ContextMenu();
        var edit = new MenuItem { Header = "编辑…", Tag = mod };
        edit.Click += ModEdit_Click;
        var delete = new MenuItem { Header = "删除", Tag = mod };
        delete.Click += ModDelete_Click;
        menu.Items.Add(edit);
        menu.Items.Add(delete);
        menu.PlacementTarget = fe;
        menu.IsOpen = true;
        e.Handled = true;
    }

    private void ModName_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not WatermarkTextBox box || box.DataContext is not ModDisplayItem mod) return;
        box.SetActualText(mod.Name);
    }

    private void ModName_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loading || sender is not WatermarkTextBox box || box.DataContext is not ModDisplayItem mod) return;
        mod.Name = box.GetActualText();
        Persist(reloadHotkeys: false);
        TxtStatus.Text = string.IsNullOrWhiteSpace(mod.Name)
            ? "已保存（请填写功能说明）"
            : $"已保存名称：{LabelOf(mod)}";
    }

    private void ModName_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && sender is UIElement el)
            el.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
    }

    private void ModEdit_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: ModDisplayItem mod }) return;
        OpenEditDialog(mod);
    }

    private void OpenEditDialog(ModDisplayItem mod)
    {
        var categories = SaveToModService.CollectCategories(_profile);
        var dlg = new ModItemEditDialog(mod, categories) { Owner = this };
        if (dlg.ShowDialog() != true) return;
        if (dlg.Deleted)
        {
            _mods.Remove(mod);
            Persist();
            TxtStatus.Text = "已删除修改项";
            return;
        }
        Persist();
        ReloadMods();
        TxtStatus.Text = $"已更新：{LabelOf(mod)}";
    }

    private void ModDelete_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not FrameworkElement { Tag: ModDisplayItem mod }) return;
        if (MessageBox.Show($"删除「{mod.DisplayLabel}」？", "确认", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        _mods.Remove(mod);
        Persist();
        TxtStatus.Text = "已删除修改项";
    }

    private void ModValue_LostFocus(object sender, RoutedEventArgs e)
    {
        if (_loading || sender is not TextBox { DataContext: ModDisplayItem mod }) return;
        Persist(reloadHotkeys: false);
        if (sender is DependencyObject dep)
        {
            var slider = FindSiblingSlider(dep);
            if (slider != null)
                SyncSliderFromTarget(slider, mod);
        }
    }

    private void ModValue_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        if (sender is UIElement el)
            el.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
    }

    private void ModSlider_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not Slider slider || slider.Tag is not ModDisplayItem mod) return;
        SyncSliderFromTarget(slider, mod);
    }

    private void ModSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        if (_loading || sender is not Slider { Tag: ModDisplayItem mod }) return;
        mod.TargetValue = FormatSliderValue(mod, e.NewValue);
    }

    private void ModApply_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: ModDisplayItem mod }) return;
        Persist();
        _ = ApplyValueModOnceAsync(mod);
    }

    private async Task ApplyValueModOnceAsync(ModDisplayItem mod)
    {
        var label = LabelOf(mod);
        if (!CanApplyToProcess())
        {
            ModFeedbackSoundService.PlayFailure();
            TxtStatus.Text = $"请先附加 {_profile.ProcessName}";
            return;
        }

        TxtStatus.Text = $"{label} 写入中…";
        var entry = mod.ToEntry();
        var (ok, err) = await SavedGameApplyService.TryApplyModAsync(entry).ConfigureAwait(true);
        if (ok)
        {
            ModFeedbackSoundService.PlaySuccess();
            TxtStatus.Text = $"{label} → {mod.TargetValue} 已写入";
        }
        else
        {
            ModFeedbackSoundService.PlayFailure();
            TxtStatus.Text = $"{label} 写入失败: {err}";
        }
    }

    private void SyncSliderFromTarget(Slider slider, ModDisplayItem mod)
    {
        _loading = true;
        try
        {
            var val = ParseModNumeric(mod);
            if (mod.ValueType.Equals("Float", StringComparison.OrdinalIgnoreCase))
            {
                slider.Minimum = Math.Max(0, val * 0.5);
                slider.Maximum = Math.Max(slider.Minimum + 1, Math.Max(val * 1.5, val + 1000));
            }
            else
            {
                slider.Minimum = 0;
                slider.Maximum = Math.Max(999999, val * 2 + 1);
            }
            slider.TickFrequency = Math.Max(1, (slider.Maximum - slider.Minimum) / 100);
            slider.Value = Math.Clamp(val, slider.Minimum, slider.Maximum);
        }
        finally
        {
            _loading = false;
        }
    }

    private static Slider? FindSiblingSlider(DependencyObject from)
    {
        if (from is FrameworkElement { Parent: StackPanel panel })
        {
            foreach (var child in panel.Children)
            {
                if (child is Slider s) return s;
            }
        }
        return null;
    }

    private static double ParseModNumeric(ModDisplayItem mod)
    {
        if (double.TryParse(mod.TargetValue?.Trim(), out var d)) return d;
        return mod.ValueType.Equals("Float", StringComparison.OrdinalIgnoreCase) ? 1000 : 100;
    }

    private static string FormatSliderValue(ModDisplayItem mod, double value) =>
        mod.ValueType.Equals("Float", StringComparison.OrdinalIgnoreCase)
            ? value.ToString("G")
            : ((long)Math.Round(value)).ToString();

    private void ModHotkey_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: ModDisplayItem mod }) return;
        var dlg = new HotkeyCaptureDialog(LabelOf(mod), mod.HotkeyModifiers, mod.HotkeyKey) { Owner = this };
        if (dlg.ShowDialog() != true) return;

        mod.HotkeyModifiers = dlg.CapturedModifiers;
        mod.HotkeyKey = dlg.CapturedKey;
        Persist();
        TxtStatus.Text = mod.HotkeyKey <= 0
            ? $"{LabelOf(mod)} 热键已清除"
            : $"{LabelOf(mod)} 热键: {mod.HotkeyText}";
    }

    private void RollbackEnabled(ModDisplayItem mod)
    {
        _loading = true;
        mod.Enabled = false;
        _loading = false;
        Persist();
    }

    private async Task TryApplyModAsync(ModDisplayItem mod, bool showDisabled)
    {
        var gen = ++_applyGeneration;
        var label = LabelOf(mod);

        if (!mod.Enabled)
        {
            if (showDisabled)
                TxtStatus.Text = $"{label} 已关闭";
            if (mod.IsAnyHookMod)
                _main.HookMods.TryRemoveHookMod(mod.ToEntry());
            return;
        }

        if (!CanApplyToProcess())
        {
            ModFeedbackSoundService.PlayFailure();
            TxtStatus.Text = $"请先附加 {_profile.ProcessName}";
            RollbackEnabled(mod);
            return;
        }

        if (mod.IsAnyHookMod)
        {
            var confirm = MessageBox.Show(
                $"「{label}」将注入 Hook DLL 并修改游戏代码，可能导致闪退。\n\n确认已在稳定方案下测试过？",
                "Hook 确认",
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (confirm != MessageBoxResult.Yes)
            {
                RollbackEnabled(mod);
                TxtStatus.Text = $"{label} 已取消启用";
                return;
            }
        }

        TxtStatus.Text = mod.IsAnyHookMod ? $"{label} Hook 注入中…" : $"{label} 解析地址中…";

        var entry = mod.ToEntry();
        try
        {
            if (entry.IsAnyHookMod)
            {
                var (ok, error) = await Task.Run(() =>
                {
                    var success = _main.HookMods.TryApplyHookMod(entry, out var err, manual: true);
                    return (success, err);
                }).ConfigureAwait(true);

                if (gen != _applyGeneration) return;

                if (ok)
                {
                    ModFeedbackSoundService.PlaySuccess();
                    var kind = entry.IsHookFuncMod ? "函数" : "写入";
                    TxtStatus.Text = $"{label} {kind} ×{mod.Multiplier} Hook 已生效";
                }
                else
                {
                    ModFeedbackSoundService.PlayFailure();
                    RollbackEnabled(mod);
                    TxtStatus.Text = $"{label} Hook 失败: {error}";
                }
                return;
            }

            var (writeOk, writeErr) = await SavedGameApplyService.TryApplyModAsync(entry).ConfigureAwait(true);
            if (gen != _applyGeneration) return;

            if (writeOk)
            {
                ModFeedbackSoundService.PlaySuccess();
                TxtStatus.Text = entry.IsToggleMod
                    ? $"{label} 已开启"
                    : $"{label} → {mod.TargetValue} 已生效";
            }
            else
            {
                ModFeedbackSoundService.PlayFailure();
                RollbackEnabled(mod);
                TxtStatus.Text = $"{label} 失败: {writeErr}";
            }
        }
        catch (Exception ex)
        {
            if (gen != _applyGeneration) return;
            ModFeedbackSoundService.PlayFailure();
            RollbackEnabled(mod);
            TxtStatus.Text = $"{label} 失败: {ex.Message}";
        }
    }

    private void ModMultiplier_Loaded(object sender, RoutedEventArgs e)
    {
        if (sender is not ComboBox cb || cb.Tag is not ModDisplayItem mod) return;
        Dispatcher.BeginInvoke(() => ApplyMultiplierSelection(cb, mod));
    }

    private void ApplyMultiplierSelection(ComboBox cb, ModDisplayItem mod)
    {
        _loading = true;
        try
        {
            foreach (ComboBoxItem item in cb.Items)
            {
                if (item.Tag is string s && float.TryParse(s, out var f) && Math.Abs(f - mod.Multiplier) < 0.01f)
                {
                    cb.SelectedItem = item;
                    return;
                }
            }
            if (cb.Items.Count > 0)
                cb.SelectedIndex = 0;
        }
        finally
        {
            _loading = false;
        }
    }

    private void ModMultiplier_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading || sender is not ComboBox cb || cb.Tag is not ModDisplayItem mod) return;
        if (cb.SelectedItem is not ComboBoxItem item || item.Tag is not string tag) return;
        if (!float.TryParse(tag, out var mult) || mult <= 0) return;
        mod.Multiplier = mult;
        Persist();
        if (mod.Enabled && mod.IsAnyHookMod)
            _ = TryApplyModAsync(mod, showDisabled: false);
    }

    private void ReloadModPacks()
    {
        if (string.IsNullOrWhiteSpace(_profile.ProcessName)) return;
        var packs = GameDataStore.LoadModPacks(_profile.ProcessName);
        CmbModPacks.ItemsSource = packs;
        if (packs.Count > 0)
            CmbModPacks.SelectedIndex = 0;
    }

    private ModPackEntry? SelectedPack =>
        CmbModPacks.SelectedItem as ModPackEntry;

    private void CmbModPacks_SelectionChanged(object sender, SelectionChangedEventArgs e) { }

    private void BtnCreatePack_Click(object sender, RoutedEventArgs e)
    {
        _profile.Mods ??= [];
        var dlg = new ModPackEditDialog(_profile.Mods) { Owner = this };
        if (dlg.ShowDialog() != true || dlg.Result == null) return;
        var packs = GameDataStore.LoadModPacks(_profile.ProcessName);
        packs.Add(dlg.Result);
        GameDataStore.SaveModPacks(_profile.ProcessName, packs);
        ReloadModPacks();
        TxtStatus.Text = $"已创建修改包「{dlg.Result.Name}」";
    }

    private void BtnEnablePack_Click(object sender, RoutedEventArgs e) => SetPackEnabled(true);

    private void BtnDisablePack_Click(object sender, RoutedEventArgs e) => SetPackEnabled(false);

    private void SetPackEnabled(bool enabled)
    {
        var pack = SelectedPack;
        if (pack == null)
        {
            TxtStatus.Text = "请先选择修改包";
            return;
        }
        var idSet = pack.ModIds.ToHashSet(StringComparer.Ordinal);
        var changed = 0;
        foreach (var mod in _mods)
        {
            if (!idSet.Contains(mod.Id)) continue;
            mod.Enabled = enabled;
            changed++;
            if (enabled)
                _ = TryApplyModAsync(mod, showDisabled: true);
        }
        if (changed == 0)
        {
            TxtStatus.Text = $"修改包「{pack.Name}」中没有匹配的修改项";
            return;
        }
        Persist();
        TxtStatus.Text = enabled
            ? $"已启用修改包「{pack.Name}」({changed} 项)"
            : $"已禁用修改包「{pack.Name}」({changed} 项)";
    }

    private void Window_Closing(object? sender, CancelEventArgs e) =>
        Persist(reloadHotkeys: true);
}
