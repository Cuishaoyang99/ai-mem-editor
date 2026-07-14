using System.ComponentModel;
using System.Runtime.CompilerServices;
using GameMemTool.Native;

namespace GameMemTool.Models;

public class ScanResultItem : INotifyPropertyChanged
{
    private string _valueText = "";
    private string _aiTag = "";

    public ulong Address { get; set; }
    public string AddressHex { get; set; } = "";

    public string ValueText
    {
        get => _valueText;
        set { _valueText = value; OnPropertyChanged(); }
    }

    public string TypeText { get; set; } = "";
    public string ModuleName { get; set; } = "";
    public string ModuleOffsetHex { get; set; } = "";
    public string Note { get; set; } = "";

    public string AiTag
    {
        get => _aiTag;
        set { _aiTag = value; OnPropertyChanged(); }
    }

    public int AiConfidence { get; set; }
    public GmeScanResult Raw { get; set; }

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
