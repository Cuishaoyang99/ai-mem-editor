using System.ComponentModel;
using System.Runtime.CompilerServices;
using GameMemTool.Native;

namespace GameMemTool.Models;

public class AddressListItem : INotifyPropertyChanged
{
    private string _description = "";
    private string _valueText = "";
    private bool _isLocked;

    public string Description
    {
        get => _description;
        set { _description = value; OnPropertyChanged(); }
    }

    public ulong Address { get; set; }

    public string AddressHex => $"0x{Address:X}";

    public string DescriptionOrAddress =>
        string.IsNullOrWhiteSpace(Description) ? AddressHex : Description;

    private GmeValueType _valueType = GmeValueType.Int32;

    public GmeValueType ValueType
    {
        get => _valueType;
        set
        {
            if (_valueType == value) return;
            _valueType = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(TypeText));
        }
    }

    public string TypeText => ValueType.ToString();

    public string ValueText
    {
        get => _valueText;
        set { _valueText = value; OnPropertyChanged(); }
    }

    public bool IsLocked
    {
        get => _isLocked;
        set
        {
            if (_isLocked == value) return;
            _isLocked = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(LockDisplay));
        }
    }

    public string LockDisplay => IsLocked ? "✓" : "";

    public string Note { get; set; } = "";

    public event PropertyChangedEventHandler? PropertyChanged;

    protected void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public static AddressListItem FromScanResult(ulong address, GmeValueType type, string valueText, string note = "") =>
        new()
        {
            Address = address,
            ValueType = type,
            ValueText = valueText,
            Note = note,
            Description = ""
        };
}

public class AddressListEntryDto
{
    public string Description { get; set; } = "";
    public ulong Address { get; set; }
    public GmeValueType ValueType { get; set; }
    public string ValueText { get; set; } = "";
    public string Note { get; set; } = "";
    public bool IsLocked { get; set; }
}
