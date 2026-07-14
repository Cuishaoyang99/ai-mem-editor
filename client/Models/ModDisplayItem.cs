using System.ComponentModel;
using System.Runtime.CompilerServices;
using GameMemTool.Services;

namespace GameMemTool.Models;

public class ModDisplayItem : INotifyPropertyChanged
{
    public string Id { get; set; } = "";

    private string _name = "";
    public string Name
    {
        get => _name;
        set
        {
            _name = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DisplayLabel));
        }
    }

    public string DisplayLabel => ModNameHelper.GetDisplayLabel(Name);

    public string ResolveType { get; set; } = "static";
    public string ValueType { get; set; } = "Int32";
    public string? StaticAddress { get; set; }
    public string Module { get; set; } = "";
    public string BaseOffsetHex { get; set; } = "0";
    public List<string> Offsets { get; set; } = [];
    public string? AobPattern { get; set; }
    public string Category { get; set; } = "";
    public string ModKind { get; set; } = "value";

    public string DisplayCategory => string.IsNullOrWhiteSpace(Category) ? "未分类" : Category;
    public bool IsToggleMod => string.Equals(ModKind, "toggle", StringComparison.OrdinalIgnoreCase);
    public bool IsHookMultiplyMod => string.Equals(ModKind, "hook_multiply", StringComparison.OrdinalIgnoreCase);
    public bool IsHookFuncMod => string.Equals(ModKind, "hook_func", StringComparison.OrdinalIgnoreCase);
    public bool IsAnyHookMod => IsHookMultiplyMod || IsHookFuncMod;
    public bool IsValueMod => !IsToggleMod && !IsAnyHookMod;

    public string ResolveHint => ResolveType switch
    {
        "pointer" => string.IsNullOrEmpty(Module)
            ? $"指针链 · {ValueType}"
            : $"指针链 · {Module} · {ValueType}",
        "aob" when IsAnyHookMod => $"Hook×{Multiplier:G} · AOB · {ValueType}",
        "aob" => $"特征码 · {ValueType}",
        _ when IsHookFuncMod => $"函数Hook×{Multiplier:G}",
        _ when IsHookMultiplyMod => $"Hook×{Multiplier:G} · {ValueType}",
        _ => $"静态 · {ValueType}"
    };

    private float _multiplier = 2f;
    public float Multiplier
    {
        get => _multiplier;
        set
        {
            _multiplier = value <= 0 ? 2f : value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(MultiplierText));
            OnPropertyChanged(nameof(ResolveHint));
        }
    }

    public string MultiplierText
    {
        get => Multiplier.ToString("G");
        set
        {
            if (float.TryParse(value?.Trim(), out var f) && f > 0)
                Multiplier = f;
        }
    }

    private int _hotkeyModifiers;
    public int HotkeyModifiers
    {
        get => _hotkeyModifiers;
        set { _hotkeyModifiers = value; OnPropertyChanged(); OnPropertyChanged(nameof(HotkeyText)); }
    }

    private int _hotkeyKey;
    public int HotkeyKey
    {
        get => _hotkeyKey;
        set { _hotkeyKey = value; OnPropertyChanged(); OnPropertyChanged(nameof(HotkeyText)); }
    }

    public string HotkeyText => HotkeyKey > 0
        ? HotkeyFormatHelper.FormatHotkey(HotkeyModifiers, HotkeyKey)
        : "点击设置";

    private bool _enabled = true;
    public bool Enabled
    {
        get => _enabled;
        set { _enabled = value; OnPropertyChanged(); }
    }

    private bool _continuousApply;
    public bool ContinuousApply
    {
        get => _continuousApply;
        set { _continuousApply = value; OnPropertyChanged(); }
    }

    private string _targetValue = "";
    public string TargetValue
    {
        get => _targetValue;
        set { _targetValue = value; OnPropertyChanged(); }
    }

    public static ModDisplayItem From(GameModEntry m) => new()
    {
        Id = string.IsNullOrWhiteSpace(m.Id) ? Guid.NewGuid().ToString("N") : m.Id,
        Name = ModNameHelper.NormalizeStoredName(m.Name),
        TargetValue = m.TargetValue,
        ResolveType = m.ResolveType,
        ValueType = m.ValueType,
        StaticAddress = m.StaticAddress,
        Module = m.Module,
        BaseOffsetHex = m.BaseOffsetHex,
        Offsets = m.Offsets.ToList(),
        AobPattern = m.AobPattern,
        Category = m.Category,
        ModKind = string.IsNullOrWhiteSpace(m.ModKind) ? "value" : m.ModKind,
        Multiplier = m.Multiplier <= 0 ? 2f : m.Multiplier,
        HotkeyModifiers = m.HotkeyModifiers,
        HotkeyKey = m.HotkeyKey,
        Enabled = m.Enabled,
        ContinuousApply = m.ContinuousApply
    };

    public GameModEntry ToEntry() => new()
    {
        Id = string.IsNullOrWhiteSpace(Id) ? Guid.NewGuid().ToString("N") : Id,
        Name = ModNameHelper.NormalizeStoredName(Name),
        TargetValue = TargetValue,
        ResolveType = ResolveType,
        ValueType = ValueType,
        StaticAddress = StaticAddress,
        Module = Module,
        BaseOffsetHex = BaseOffsetHex,
        Offsets = Offsets.ToList(),
        AobPattern = AobPattern,
        Category = Category,
        ModKind = ModKind,
        Multiplier = Multiplier <= 0 ? 2f : Multiplier,
        HotkeyModifiers = HotkeyModifiers,
        HotkeyKey = HotkeyKey,
        Enabled = Enabled,
        ContinuousApply = ContinuousApply
    };

    public void SyncFrom(GameModEntry entry)
    {
        Name = ModNameHelper.NormalizeStoredName(entry.Name);
        TargetValue = entry.TargetValue;
        ResolveType = entry.ResolveType;
        ValueType = entry.ValueType;
        StaticAddress = entry.StaticAddress;
        Module = entry.Module;
        BaseOffsetHex = entry.BaseOffsetHex;
        Offsets = entry.Offsets.ToList();
        AobPattern = entry.AobPattern;
        Category = entry.Category;
        ModKind = string.IsNullOrWhiteSpace(entry.ModKind) ? "value" : entry.ModKind;
        Multiplier = entry.Multiplier <= 0 ? 2f : entry.Multiplier;
        HotkeyModifiers = entry.HotkeyModifiers;
        HotkeyKey = entry.HotkeyKey;
        Enabled = entry.Enabled;
        ContinuousApply = entry.ContinuousApply;
        OnPropertyChanged(nameof(DisplayCategory));
        OnPropertyChanged(nameof(IsValueMod));
        OnPropertyChanged(nameof(IsToggleMod));
        OnPropertyChanged(nameof(IsHookMultiplyMod));
        OnPropertyChanged(nameof(IsHookFuncMod));
        OnPropertyChanged(nameof(IsAnyHookMod));
        OnPropertyChanged(nameof(HotkeyText));
        OnPropertyChanged(nameof(DisplayLabel));
        OnPropertyChanged(nameof(ResolveHint));
        OnPropertyChanged(nameof(MultiplierText));
    }

    public event PropertyChangedEventHandler? PropertyChanged;
    private void OnPropertyChanged([CallerMemberName] string? name = null) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
