using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using GameMemTool.Models;
using GameMemTool.Services;
using Microsoft.Win32;

namespace GameMemTool.Windows;

public partial class GameModifierLauncherWindow : Window
{
    private readonly MainWindow _main;
    private readonly ObservableCollection<SavedGameProfile> _games = [];

    public GameModifierLauncherWindow(MainWindow main)
    {
        _main = main;
        InitializeComponent();
        LstGames.ItemsSource = _games;
        ReloadGames();
    }

    private void ReloadGames()
    {
        _games.Clear();
        foreach (var g in SavedGameStorage.LoadAll())
            _games.Add(g);
        if (_games.Count == 0)
            TxtHint.Text = "暂无已保存游戏。可「新建」或先用 AI/扫描添加修改项。";
    }

    private SavedGameProfile? GetSelected() => LstGames.SelectedItem as SavedGameProfile;

    private List<SavedGameProfile> GetSelectedGames() =>
        LstGames.SelectedItems.Cast<SavedGameProfile>().ToList();

    private void BtnOpen_Click(object sender, RoutedEventArgs e)
    {
        var game = GetSelected();
        if (game == null)
        {
            MessageBox.Show("请先选择一个游戏。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }
        _main.OpenGameModifierPage(game);
    }

    private void LstGames_MouseDoubleClick(object sender, MouseButtonEventArgs e) => BtnOpen_Click(sender, e);

    private void LstGames_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var selected = GetSelectedGames();
        if (selected.Count == 1)
            TxtHint.Text = $"{selected[0].ProcessName} | {selected[0].Mods?.Count ?? 0} 项修改";
        else if (selected.Count > 1)
            TxtHint.Text = $"已选 {selected.Count} 个游戏，可点「导出」";
    }

    private void BtnExport_Click(object sender, RoutedEventArgs e)
    {
        var selected = GetSelectedGames();
        if (selected.Count == 0)
        {
            MessageBox.Show("请先选择一个或多个游戏。", "导出", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var dlg = new SaveFileDialog
        {
            Title = "导出游戏修改器",
            Filter = "游戏修改器配置 (*.json)|*.json",
            FileName = "game_mods_export.json",
            DefaultExt = ".json"
        };
        if (dlg.ShowDialog() != true) return;

        try
        {
            SavedGameStorage.ExportToFile(dlg.FileName, selected);
            MessageBox.Show($"已导出 {selected.Count} 个游戏配置。", "导出", MessageBoxButton.OK, MessageBoxImage.Information);
            TxtHint.Text = $"已导出 {selected.Count} 个游戏到 {dlg.FileName}";
        }
        catch (Exception ex)
        {
            MessageBox.Show($"导出失败：{ex.Message}", "导出", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnImport_Click(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Title = "导入游戏修改器",
            Filter = "游戏修改器配置 (*.json)|*.json",
            DefaultExt = ".json"
        };
        if (dlg.ShowDialog() != true) return;

        try
        {
            var imported = SavedGameStorage.ImportFromFile(dlg.FileName);
            var count = SavedGameStorage.MergeImported(imported);
            var modCount = imported.Sum(g => g.Mods?.Count ?? 0);
            _main.ReloadModHotkeys();
            _main.NotifyModifierPagesChanged();
            ReloadGames();
            TxtHint.Text = $"已导入 {count} 个游戏，共 {modCount} 项修改";
            MessageBox.Show($"已导入 {count} 个游戏，共 {modCount} 项修改。", "导入", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"导入失败：{ex.Message}", "导入", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void BtnNew_Click(object sender, RoutedEventArgs e)
    {
        var proc = _main.GetAttachedProcess();
        var processName = proc?.Name ?? "";
        if (!string.IsNullOrWhiteSpace(processName) &&
            SavedGameStorage.ProcessNameExists(processName))
        {
            if (MessageBox.Show(
                    $"已存在进程名「{processName}」的配置，仍要新建吗？（建议直接打开已有项）",
                    "提示", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
                return;
        }

        var game = new SavedGameProfile
        {
            DisplayName = proc != null ? proc.WindowTitle : "新游戏",
            ProcessName = processName,
            ProcessPathHint = proc?.Path
        };
        _games.Add(game);
        SavedGameStorage.SaveAll(_games);
        LstGames.SelectedItem = game;
        TxtHint.Text = "已新建，可「打开」进入修改页";
    }

    private void BtnDelete_Click(object sender, RoutedEventArgs e)
    {
        var game = GetSelected();
        if (game == null) return;
        if (MessageBox.Show($"删除「{game.DisplayName}」？", "确认", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;
        _main.CloseGameModifierPage(game.Id);
        _games.Remove(game);
        SavedGameStorage.SaveAll(_games);
        TxtHint.Text = "已删除";
    }

    private void BtnImportFromList_Click(object sender, RoutedEventArgs e)
    {
        var game = GetSelected();
        if (game == null)
        {
            MessageBox.Show("请先选择或新建一个游戏。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        var items = _main.GetAddressListItems();
        if (items.Count == 0)
        {
            MessageBox.Show("地址列表为空。", "提示", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        game.Mods ??= [];
        var added = 0;
        foreach (var item in items)
        {
            if (game.Mods.Any(m => m.ResolveType == "static" && m.StaticAddress == item.AddressHex))
                continue;

            var dlg = new SaveToModDialog(item, game, $"导入到「{game.DisplayName}」— 请填写功能说明。") { Owner = this };
            if (dlg.ShowDialog() != true || dlg.Result == null)
                continue;

            var entry = SaveToModService.BuildEntry(dlg.Result);
            SaveToModService.AddEntryToProfile(game, entry);
            added++;
        }

        if (added == 0)
        {
            TxtHint.Text = "未导入新项（可能已全部存在或已取消）";
            return;
        }

        SaveToModService.SaveProfile(game, _main);
        ReloadGames();
        LstGames.SelectedItem = _games.FirstOrDefault(g => g.Id == game.Id);
        TxtHint.Text = $"已导入 {added} 项到「{game.DisplayName}」";
    }
}
