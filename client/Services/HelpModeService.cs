namespace GameMemTool.Services;

public static class HelpModeService
{
    public static bool IsHelpModeEnabled { get; private set; }

    public static event Action<bool>? HelpModeChanged;

    public static void Toggle()
    {
        SetEnabled(!IsHelpModeEnabled);
    }

    public static void SetEnabled(bool enabled)
    {
        if (IsHelpModeEnabled == enabled) return;
        IsHelpModeEnabled = enabled;
        HelpModeChanged?.Invoke(enabled);
    }
}
