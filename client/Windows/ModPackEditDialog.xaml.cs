using System.Windows;
using GameMemTool.Models;
using GameMemTool.Services;

namespace GameMemTool.Windows;

public partial class ModPackEditDialog : Window
{
    public ModPackEntry? Result { get; private set; }

    public ModPackEditDialog(IEnumerable<GameModEntry> mods)
    {
        InitializeComponent();
        LstMods.ItemsSource = mods.Select(m => new ModPickItem(m)).ToList();
        Loaded += (_, _) =>
        {
            foreach (ModPickItem item in LstMods.Items)
                LstMods.SelectedItems.Add(item);
        };
    }

    private void BtnOk_Click(object sender, RoutedEventArgs e)
    {
        var name = TxtPackName.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
        {
            MessageBox.Show("请输入包名称", "提示");
            return;
        }
        var ids = LstMods.SelectedItems.Cast<ModPickItem>().Select(i => i.Mod.Id).Where(id => !string.IsNullOrWhiteSpace(id)).ToList();
        if (ids.Count == 0)
        {
            MessageBox.Show("请至少选择一个修改项", "提示");
            return;
        }
        Result = new ModPackEntry { Name = name, ModIds = ids };
        DialogResult = true;
    }

    private sealed class ModPickItem
    {
        public ModPickItem(GameModEntry entry) => Mod = entry;
        public GameModEntry Mod { get; }
        public string Label => string.IsNullOrWhiteSpace(Mod.Name) ? Mod.Id : Mod.Name;
        public override string ToString() => Label;
    }
}
