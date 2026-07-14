using System.Globalization;
using System.Windows.Data;
using GameMemTool.Native;

namespace GameMemTool.Converters;

public class GmeValueTypeConverter : IValueConverter
{
    public static GmeValueType[] AllTypes { get; } =
    [
        GmeValueType.Byte,
        GmeValueType.Int16,
        GmeValueType.Int32,
        GmeValueType.Int64,
        GmeValueType.Float,
        GmeValueType.Double
    ];

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is GmeValueType t ? t.ToString() : GmeValueType.Int32.ToString();

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        Enum.TryParse<GmeValueType>(value?.ToString(), out var t) ? t : GmeValueType.Int32;
}
