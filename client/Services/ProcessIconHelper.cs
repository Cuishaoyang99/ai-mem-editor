using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GameMemTool.Services;

public static class ProcessIconHelper
{
    private static readonly Dictionary<string, ImageSource> Cache = new(StringComparer.OrdinalIgnoreCase);
    private static ImageSource? _defaultIcon;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool QueryFullProcessImageName(IntPtr hProcess, int dwFlags,
        System.Text.StringBuilder lpExeName, ref int lpdwSize);

    public static string? GetProcessPath(int pid)
    {
        try
        {
            using var process = System.Diagnostics.Process.GetProcessById(pid);
            try
            {
                var path = process.MainModule?.FileName;
                if (!string.IsNullOrEmpty(path)) return path;
            }
            catch { /* access denied */ }

            var handle = OpenProcess(0x1000, false, pid); // PROCESS_QUERY_LIMITED_INFORMATION
            if (handle == IntPtr.Zero) return null;
            try
            {
                var sb = new System.Text.StringBuilder(1024);
                int size = sb.Capacity;
                if (QueryFullProcessImageName(handle, 0, sb, ref size))
                    return sb.ToString();
            }
            finally
            {
                CloseHandle(handle);
            }
        }
        catch { }
        return null;
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inherit, int pid);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr h);

    public static ImageSource GetIconForPath(string? exePath)
    {
        if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
            return GetDefaultIcon();

        if (Cache.TryGetValue(exePath, out var cached))
            return cached;

        try
        {
            using var icon = Icon.ExtractAssociatedIcon(exePath);
            if (icon != null)
            {
                var src = Imaging.CreateBitmapSourceFromHIcon(
                    icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(16, 16));
                src.Freeze();
                Cache[exePath] = src;
                return src;
            }
        }
        catch { }

        return GetDefaultIcon();
    }

    public static ImageSource GetIconForProcess(int pid, string processName)
    {
        var path = GetProcessPath(pid);
        if (!string.IsNullOrEmpty(path))
            return GetIconForPath(path);

        var systemPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System),
            processName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? processName : processName + ".exe");
        if (File.Exists(systemPath))
            return GetIconForPath(systemPath);

        return GetDefaultIcon();
    }

    private static ImageSource GetDefaultIcon()
    {
        if (_defaultIcon != null) return _defaultIcon;
        try
        {
            var sys = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "shell32.dll");
            using var icon = Icon.ExtractAssociatedIcon(sys);
            if (icon != null)
            {
                _defaultIcon = Imaging.CreateBitmapSourceFromHIcon(
                    icon.Handle, Int32Rect.Empty, BitmapSizeOptions.FromWidthAndHeight(16, 16));
                _defaultIcon.Freeze();
            }
        }
        catch
        {
            _defaultIcon = CreatePlaceholder();
        }
        return _defaultIcon ?? CreatePlaceholder();
    }

    private static ImageSource CreatePlaceholder()
    {
        var bmp = new WriteableBitmap(16, 16, 96, 96, PixelFormats.Bgra32, null);
        bmp.Freeze();
        return bmp;
    }
}
