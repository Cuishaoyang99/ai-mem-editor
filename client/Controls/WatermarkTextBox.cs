using System.Windows;
using System.Windows.Controls;

namespace GameMemTool.Controls;

public class WatermarkTextBox : TextBox
{
    public static readonly DependencyProperty WatermarkProperty =
        DependencyProperty.Register(nameof(Watermark), typeof(string), typeof(WatermarkTextBox),
            new PropertyMetadata("未命名修改项", OnWatermarkChanged));

    public string Watermark
    {
        get => (string)GetValue(WatermarkProperty);
        set => SetValue(WatermarkProperty, value);
    }

    public WatermarkTextBox()
    {
        GotFocus += (_, _) => UpdateWatermarkDisplay();
        LostFocus += (_, _) => UpdateWatermarkDisplay();
        TextChanged += (_, _) =>
        {
            if (IsFocused) return;
            UpdateWatermarkDisplay();
        };
        Loaded += (_, _) => UpdateWatermarkDisplay();
    }

    private static void OnWatermarkChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is WatermarkTextBox box)
            box.UpdateWatermarkDisplay();
    }

    private void UpdateWatermarkDisplay()
    {
        if (IsFocused)
        {
            if (Text == Watermark)
                Text = "";
            Foreground = System.Windows.Media.Brushes.Black;
            return;
        }

        if (string.IsNullOrWhiteSpace(Text))
        {
            Text = Watermark;
            Foreground = System.Windows.Media.Brushes.Gray;
        }
        else
        {
            Foreground = System.Windows.Media.Brushes.Black;
        }
    }

    public string GetActualText()
    {
        var t = Text?.Trim() ?? "";
        return string.Equals(t, Watermark, StringComparison.Ordinal) ? "" : t;
    }

    public void SetActualText(string? value)
    {
        Text = string.IsNullOrWhiteSpace(value) ? Watermark : value;
        Foreground = string.IsNullOrWhiteSpace(value)
            ? System.Windows.Media.Brushes.Gray
            : System.Windows.Media.Brushes.Black;
    }
}
