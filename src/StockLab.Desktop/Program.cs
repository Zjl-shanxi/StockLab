// ********************************************
//  ClassName：       Program.cs
//  CreateTime：      2026-11-30  18:28
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  18:30
//  UpdateAuthor：    DeepSeek
// ********************************************

using System;
using System.IO;
using Avalonia;
using Serilog;
using StockLab.Core.Updates;
using StockLab.UI;
using StockLab.UI.Common;

namespace StockLab.Desktop;

/// <summary>桌面端启动入口：初始化 Serilog，然后交由 Avalonia 经典桌面生命周期运行。</summary>
internal static class Program
{
    /// <summary>日志输出目录：程序目录下 Logs，便于绿色版直接带走。</summary>
    private static string LogDirectory => Path.Combine(AppContext.BaseDirectory, "Logs");

    [STAThread]
    public static void Main(string[] args)
    {
        StartupTrace.Start();
        ConfigureLogging();

        // 单实例：已经在跑就不再开第二个进程，只把前一个唤醒到前台
        if (!SingleInstance.TryAcquire(() => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
                StockLab.UI.Views.MonitorHost.WakeUp())))
        {
            Log.Information("检测到已有实例，已发送唤醒信号并退出");
            return;
        }

        // GitHub Releases 更新服务：桌面宿主注册 Windows 绿色版更新器；Android 宿主在自己的进程中注册 APK 更新器。
        try
        {
            var updater = GitHubReleasesUpdater.CreateForCurrentInstall();
            AppUpdates.Current = updater;
            Log.Information("更新服务已启用：当前 {Version}，安装目录 {InstallRoot}，自动替换={CanInstall}",
                updater.CurrentVersion, updater.InstallRoot, updater.CanInstallInPlace);
        }
        catch (Exception ex)
        {
            AppUpdates.Current = null;
            Log.Warning(ex, "初始化 GitHub Releases 更新服务失败");
        }

        try
        {
            BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            Log.Fatal(ex, "应用异常退出");
        }
        finally
        {
            SingleInstance.Release();
            Log.CloseAndFlush();
        }
    }

    /// <summary>Avalonia 应用构建配置，供设计器与单元测试复用。</summary>
    public static AppBuilder BuildAvaloniaApp() =>
        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            .LogToTrace();

    /// <summary>
    /// 初始化日志。写入失败（例如安装到只读目录）时静默降级，不影响界面使用。
    /// </summary>
    private static void ConfigureLogging()
    {
        try
        {
            Directory.CreateDirectory(LogDirectory);
            Log.Logger = new LoggerConfiguration()
                .MinimumLevel.Information()
                .WriteTo.File(
                    Path.Combine(LogDirectory, "app-.log"),
                    rollingInterval: RollingInterval.Day,
                    outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {Message:lj}{NewLine}{Exception}")
                .CreateLogger();

            AppLog.Initialize(
                message => Log.Information("{Message}", message),
                (message, exception) => Log.Error(exception, "{Message}", message));
        }
        catch
        {
            // 只读目录或受限环境：退化为 Debug 输出
        }
    }
}
