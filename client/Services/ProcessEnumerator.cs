using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows.Media;

namespace GameMemTool.Services;

public class ProcessEntry
{
    public ImageSource? Icon { get; set; }
    public string Name { get; set; } = "";
    public uint Pid { get; set; }
    public string WindowTitle { get; set; } = "";
    public string Path { get; set; } = "";
    public bool Is64Bit { get; set; }
    public string ArchLabel => Is64Bit ? "64" : "32";
    public bool HasWindow { get; set; }
}

public static class ProcessEnumerator
{
    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool IsWow64Process(IntPtr hProcess, out bool wow64Process);

    public static List<ProcessEntry> Enumerate(bool applicationsOnly)
    {
        var list = new List<ProcessEntry>();
        Process[] processes;
        try
        {
            processes = Process.GetProcesses();
        }
        catch
        {
            return list;
        }

        foreach (var p in processes)
        {
            try
            {
                if (p.Id <= 0) continue;
                var hasWindow = p.MainWindowHandle != IntPtr.Zero;
                if (applicationsOnly && !hasWindow) continue;

                var name = p.ProcessName;
                var title = hasWindow ? p.MainWindowTitle : "";
                var path = ProcessIconHelper.GetProcessPath(p.Id) ?? "";
                var is64 = Detect64Bit(p);

                list.Add(new ProcessEntry
                {
                    Pid = (uint)p.Id,
                    Name = name,
                    WindowTitle = string.IsNullOrEmpty(title) ? "(无窗口标题)" : title,
                    Path = path,
                    HasWindow = hasWindow,
                    Is64Bit = is64,
                    Icon = ProcessIconHelper.GetIconForProcess(p.Id, name)
                });
            }
            catch { }
            finally
            {
                p.Dispose();
            }
        }

        return list.OrderBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    private static bool Detect64Bit(Process process)
    {
        if (!Environment.Is64BitOperatingSystem) return false;
        try
        {
            if (!IsWow64Process(process.Handle, out var wow64))
                return Environment.Is64BitProcess;
            return !wow64;
        }
        catch
        {
            return Environment.Is64BitProcess;
        }
    }

    public static IEnumerable<ProcessEntry> Filter(IEnumerable<ProcessEntry> source, string? keyword)
    {
        if (string.IsNullOrWhiteSpace(keyword))
            return source;

        keyword = keyword.Trim();
        return source.Where(e =>
            e.Name.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
            e.Pid.ToString().Contains(keyword) ||
            e.WindowTitle.Contains(keyword, StringComparison.OrdinalIgnoreCase) ||
            e.Path.Contains(keyword, StringComparison.OrdinalIgnoreCase));
    }
}
