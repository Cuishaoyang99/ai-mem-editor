using System.Windows;
using System.Windows.Threading;
using GameMemTool.Services;

namespace GameMemTool;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnDomainUnhandledException;
        base.OnStartup(e);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        HandleCrash(e.Exception);
        e.Handled = true;
    }

    private void OnDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
            HandleCrash(ex);
    }

    private static void HandleCrash(Exception ex)
    {
        FileLogger.LogError("未处理异常", ex);
        var dumpPath = CrashDumpService.TryWriteCurrentProcessDump(ex);
        var dumpHint = dumpPath != null ? $"\n\n转储已保存:\n{dumpPath}" : "";
        MessageBox.Show(
            $"发生未处理错误：\n{ex.Message}{dumpHint}",
            "GameMemTool",
            MessageBoxButton.OK,
            MessageBoxImage.Error);
    }
}
