using System.Windows;
using GameMemTool.Help;

namespace GameMemTool.Windows;

public partial class HelpOverviewWindow : Window
{
    public HelpOverviewWindow()
    {
        InitializeComponent();
        ItemsHelp.ItemsSource = HelpTexts.AllItems.Select(x => new { x.Title, x.Text }).ToList();
    }

    private void BtnClose_Click(object sender, RoutedEventArgs e) => Close();
}
