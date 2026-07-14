using System.Windows;

using GameMemTool.Native;

using GameMemTool.Services;



namespace GameMemTool.Windows;



public partial class ImportAddressDialog : Window

{

    public IReadOnlyList<AddressImportEntry> ParsedEntries { get; private set; } = [];



    public ImportAddressDialog()

    {

        InitializeComponent();

    }



    private GmeValueType GetSelectedType() => CmbType.SelectedIndex switch

    {

        0 => GmeValueType.Byte,

        1 => GmeValueType.Int16,

        3 => GmeValueType.Int64,

        4 => GmeValueType.Float,

        5 => GmeValueType.Double,

        _ => GmeValueType.Int32

    };



    private void BtnOk_Click(object sender, RoutedEventArgs e)

    {

        var type = GetSelectedType();

        var entry = AddressImportHelper.TryParseLine(TxtAddress.Text.Trim(), type);

        if (entry == null)

        {

            MessageBox.Show("请输入有效十六进制地址，例如 0x12345678",

                "提示", MessageBoxButton.OK, MessageBoxImage.Information);

            return;

        }



        ParsedEntries = [entry.Value];

        DialogResult = true;

        Close();

    }

}

