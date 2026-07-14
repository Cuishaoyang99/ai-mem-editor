using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using GameMemTool.Services;

namespace GameMemTool.Controls;

public static class HelpTooltipBehavior
{
    private static readonly Dictionary<FrameworkElement, Popup> Popups = new();

    public static readonly DependencyProperty HelpTextProperty =
        DependencyProperty.RegisterAttached(
            "HelpText", typeof(string), typeof(HelpTooltipBehavior),
            new PropertyMetadata(null, OnHelpPropertiesChanged));

    public static readonly DependencyProperty HelpTitleProperty =
        DependencyProperty.RegisterAttached(
            "HelpTitle", typeof(string), typeof(HelpTooltipBehavior),
            new PropertyMetadata("帮助", OnHelpPropertiesChanged));

    public static string GetHelpText(DependencyObject obj) => (string)obj.GetValue(HelpTextProperty);
    public static void SetHelpText(DependencyObject obj, string value) => obj.SetValue(HelpTextProperty, value);

    public static string GetHelpTitle(DependencyObject obj) => (string)obj.GetValue(HelpTitleProperty);
    public static void SetHelpTitle(DependencyObject obj, string value) => obj.SetValue(HelpTitleProperty, value);

    private static void OnHelpPropertiesChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not FrameworkElement element) return;
        Unhook(element);
        if (string.IsNullOrWhiteSpace(GetHelpText(element))) return;
        Hook(element);
    }

    private static void Hook(FrameworkElement element)
    {
        element.MouseEnter += OnMouseEnter;
        element.MouseLeave += OnMouseLeave;
    }

    private static void Unhook(FrameworkElement element)
    {
        element.MouseEnter -= OnMouseEnter;
        element.MouseLeave -= OnMouseLeave;
        HidePopup(element);
    }

    private static void OnMouseEnter(object sender, MouseEventArgs e)
    {
        if (!HelpModeService.IsHelpModeEnabled) return;
        if (sender is not FrameworkElement element) return;
        ShowPopup(element);
    }

    private static void OnMouseLeave(object sender, MouseEventArgs e)
    {
        if (sender is not FrameworkElement element) return;
        HidePopup(element);
    }

    private static void ShowPopup(FrameworkElement placementTarget)
    {
        var text = GetHelpText(placementTarget);
        if (string.IsNullOrWhiteSpace(text)) return;

        var title = GetHelpTitle(placementTarget);
        if (!Popups.TryGetValue(placementTarget, out var popup))
        {
            popup = CreatePopup(placementTarget);
            Popups[placementTarget] = popup;
        }

        if (popup.Child is Border border && border.Child is StackPanel panel)
        {
            ((TextBlock)panel.Children[0]).Text = title;
            ((TextBlock)panel.Children[1]).Text = text;
        }

        popup.IsOpen = true;
    }

    private static void HidePopup(FrameworkElement placementTarget)
    {
        if (Popups.TryGetValue(placementTarget, out var popup))
            popup.IsOpen = false;
    }

    public static void CloseAllPopups()
    {
        foreach (var popup in Popups.Values)
            popup.IsOpen = false;
    }

    private static Popup CreatePopup(FrameworkElement placementTarget)
    {
        var titleBlock = new TextBlock
        {
            FontWeight = FontWeights.SemiBold,
            Margin = new Thickness(0, 0, 0, 4)
        };
        var bodyBlock = new TextBlock
        {
            TextWrapping = TextWrapping.Wrap,
            MaxWidth = 300
        };
        var stack = new StackPanel();
        stack.Children.Add(titleBlock);
        stack.Children.Add(bodyBlock);

        var border = new Border
        {
            Background = Brushes.LightYellow,
            BorderBrush = new SolidColorBrush(Color.FromRgb(0xAC, 0xA8, 0x99)),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8),
            Child = stack
        };

        return new Popup
        {
            PlacementTarget = placementTarget,
            Placement = PlacementMode.Bottom,
            StaysOpen = false,
            AllowsTransparency = true,
            PopupAnimation = PopupAnimation.Fade,
            Child = border
        };
    }
}
