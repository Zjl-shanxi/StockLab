// ********************************************
//  ClassName：       App.axaml.cs
//  CreateTime：      2026-11-30  18:22
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  18:26
//  UpdateAuthor：    DeepSeek
// ********************************************

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using StockLab.Core.Storage;
using StockLab.UI.Common;
using StockLab.UI.ViewModels;
using StockLab.UI.Views;

namespace StockLab.UI;

/// <summary>
/// 应用入口。桌面端挂 <see cref="MainWindow"/>，浏览器/安卓等单视图平台挂 <see cref="MainView"/>，
/// 两端共用同一个 <see cref="MainViewModel"/> 单例，保证参数与结果状态一致。
/// </summary>
public partial class App : Application
{
    /// <inheritdoc />
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    /// <inheritdoc />
    public override void OnFrameworkInitializationCompleted()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            AppLog.Error("未捕获异常", args.ExceptionObject as Exception);

        var viewModel = MainViewModel.Instance;

        switch (ApplicationLifetime)
        {
            case IClassicDesktopStyleApplicationLifetime desktop:
            {
                // 全局热键：切换浮窗显示 / 隐藏（Windows 生效）
                StockLab.UI.Common.PortfolioShortcuts.ToggleFloating = () =>
                    StockLab.UI.Views.MonitorHost.ToggleActiveWindow(viewModel.Portfolio);
                StockLab.UI.Common.PortfolioShortcuts.HotkeyChanged += text =>
                    StockLab.UI.Common.GlobalHotkey.Start(text, out _);
                var window = new MainWindow { DataContext = viewModel, Title = "JaSeq 股票管理 · " + BuildInfo.Text };
                window.Opened += (_, _) => viewModel.AttachStorageProvider(window.StorageProvider);
                desktop.MainWindow = window;

                // 浮窗 / 大屏显示时主窗口是隐藏的，不能让「最后一个窗口关闭」直接退出应用
                desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                window.Closed += (_, _) =>
                {
                    MonitorHost.CloseAll();
                    desktop.Shutdown();
                };

                // 退出时一并关掉大屏 / 浮窗，避免残留置顶窗口
                desktop.Exit += (_, _) => MonitorHost.CloseAll();
                break;
            }

            case ISingleViewApplicationLifetime singleView:
            {
                var view = new MainView { DataContext = viewModel };
                view.AttachedToVisualTree += (_, _) =>
                    viewModel.AttachStorageProvider(TopLevel.GetTopLevel(view)?.StorageProvider);
                singleView.MainView = view;
                break;
            }
        }

        // 启动即打印构建标识：控制台 / 日志都能确认跑的是哪一版
        Console.WriteLine($"[JaSeq] {BuildInfo.Text}");
        AppLog.Info($"[JaSeq] 启动 {BuildInfo.Text}");

        base.OnFrameworkInitializationCompleted();

        // 载入持仓、自选股与上次参数：主文件在解决方案根的 Settings，调试目录同步一份镜像
        var location = SettingsLocator.Resolve();
        viewModel.Initialize(location.Directory, location.Note, location.MirrorDirectory);

        // 配置已载入，再按用户设置的组合注册全局热键（之前是在载入前注册，永远用的默认值）
        StockLab.UI.Common.GlobalHotkey.Start(viewModel.Settings.HotkeyText, out var hotkeyMessage);
        StockLab.UI.Common.PortfolioShortcuts.Status = hotkeyMessage;

        // 支持 --theme light / --theme dark 直接指定主题（也方便命令行验证）
        var args = Environment.GetCommandLineArgs();
        var themeIndex = Array.FindIndex(args, a => string.Equals(a, "--theme", StringComparison.OrdinalIgnoreCase));
        if (themeIndex >= 0 && themeIndex + 1 < args.Length)
        {
            ThemeManager.Apply(args[themeIndex + 1]);
        }

        object? bgValue = null;
        Application.Current?.TryGetResource("BrushBg", null, out bgValue);
        var bg = (bgValue as Avalonia.Media.SolidColorBrush)?.Color.ToString() ?? "null";
        AppLog.Info($"[JaSeq] 主题={ThemeManager.Current} BrushBg={bg}");
        Console.WriteLine($"[JaSeq] 主题={ThemeManager.Current} BrushBg={bg}");

        // 首屏刷新持仓看板（默认页）
        _ = viewModel.InitializeAsync();

        // --float / --screen：启动即进入对应形态（也方便自动化验证）
        if (args.Contains("--float", StringComparer.OrdinalIgnoreCase))
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() => MonitorHost.ShowFloating(viewModel.Portfolio));
        }
        else if (args.Contains("--screen", StringComparer.OrdinalIgnoreCase))
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() => MonitorHost.ShowScreen(viewModel.Portfolio));
        }
    }
}
