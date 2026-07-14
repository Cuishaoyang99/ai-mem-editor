using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace GameMemTool.Controls;

public partial class ToggleSwitch : UserControl
{
    private const double ThumbTravel = 24;

    public static readonly DependencyProperty IsCheckedProperty =
        DependencyProperty.Register(
            nameof(IsChecked),
            typeof(bool),
            typeof(ToggleSwitch),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnIsCheckedChanged));

    public static readonly RoutedEvent CheckedEvent =
        EventManager.RegisterRoutedEvent(nameof(Checked), RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(ToggleSwitch));

    public static readonly RoutedEvent UncheckedEvent =
        EventManager.RegisterRoutedEvent(nameof(Unchecked), RoutingStrategy.Bubble, typeof(RoutedEventHandler), typeof(ToggleSwitch));

    public ToggleSwitch()
    {
        InitializeComponent();
        Loaded += (_, _) => UpdateVisual(false);
    }

    public bool IsChecked
    {
        get => (bool)GetValue(IsCheckedProperty);
        set => SetValue(IsCheckedProperty, value);
    }

    public event RoutedEventHandler Checked
    {
        add => AddHandler(CheckedEvent, value);
        remove => RemoveHandler(CheckedEvent, value);
    }

    public event RoutedEventHandler Unchecked
    {
        add => AddHandler(UncheckedEvent, value);
        remove => RemoveHandler(UncheckedEvent, value);
    }

    private static void OnIsCheckedChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is ToggleSwitch sw)
            sw.UpdateVisual(true);
    }

    private void Root_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        e.Handled = true;
        SetChecked(!IsChecked, fromUser: true);
    }

    private void Root_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key is Key.Space or Key.Enter)
        {
            e.Handled = true;
            SetChecked(!IsChecked, fromUser: true);
        }
    }

    private void SetChecked(bool value, bool fromUser)
    {
        if (IsChecked == value) return;
        IsChecked = value;
        if (fromUser)
            RaiseEvent(new RoutedEventArgs(value ? CheckedEvent : UncheckedEvent, this));
    }

    private void UpdateVisual(bool animate)
    {
        if (Track == null || Thumb == null) return;

        var on = IsChecked;
        Track.Background = new SolidColorBrush(on ? Color.FromRgb(0x4C, 0xAF, 0x50) : Color.FromRgb(0xC8, 0xC8, 0xC8));
        Track.BorderBrush = new SolidColorBrush(on ? Color.FromRgb(0x43, 0xA0, 0x47) : Color.FromRgb(0xB0, 0xB0, 0xB0));
        TxtOff.Opacity = on ? 0 : 1;
        TxtOn.Opacity = on ? 1 : 0;

        if (Thumb.RenderTransform is not TranslateTransform tt)
        {
            tt = new TranslateTransform();
            Thumb.RenderTransform = tt;
        }

        var target = on ? ThumbTravel : 0;
        if (animate && IsLoaded)
        {
            tt.BeginAnimation(
                TranslateTransform.XProperty,
                new DoubleAnimation(target, TimeSpan.FromMilliseconds(120))
                {
                    EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
                });
        }
        else
        {
            tt.BeginAnimation(TranslateTransform.XProperty, null);
            tt.X = target;
        }
    }
}
