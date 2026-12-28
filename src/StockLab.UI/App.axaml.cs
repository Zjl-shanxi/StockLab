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
        StartupTrace.Mark("App.OnFrameworkInitializationCompleted");
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            AppLog.Error("未捕获异常", args.ExceptionObject as Exception);

        // 安卓/浏览器的系统字体常常缺中文粗体，统一换成随包分发的 Noto Sans SC
        if (OperatingSystem.IsAndroid() || OperatingSystem.IsBrowser() || OperatingSystem.IsIOS())
        {
            var cjk = new Avalonia.Media.FontFamily("avares://StockLab.UI/Assets/Fonts#Noto Sans SC");
            Resources["FontUI"] = cjk;
            Resources["FontNumber"] = cjk;
        }

        var viewModel = MainViewModel.Instance;
        StartupTrace.Mark("after MainViewModel.Instance");

        // 先载入配置（读本地文件，很快）再建界面：第一个画面就是有数据的状态，
        // 不会先闪一下「还没有持仓」的空壳。
        var location = SettingsLocator.Resolve();
        Console.WriteLine($"[JaSeq] settingsDir={location.Directory ?? "null"} note={location.Note ?? "-"}");
        viewModel.Initialize(location.Directory, location.Note, location.MirrorDirectory);
        StartupTrace.Mark("after viewModel.Initialize");

        switch (ApplicationLifetime)
        {
            case IClassicDesktopStyleApplicationLifetime desktop:
            {
                // 全局热键：切换浮窗显示 / 隐藏（Windows 生效）
                StockLab.UI.Common.PortfolioShortcuts.ToggleFloating = () =>
                    StockLab.UI.Views.MonitorHost.ToggleActiveWindow(viewModel.Portfolio);
                StockLab.UI.Common.PortfolioShortcuts.HotkeyChanged += text =>
                    StockLab.UI.Common.GlobalHotkey.Start(text, out _);
                var window = new MainWindow { DataContext = viewModel, Title = "JaSeq 持仓统筹 · " + BuildInfo.Text };
                window.Opened += (_, _) =>
                {
                    viewModel.AttachStorageProvider(window.StorageProvider);

                    // 窗口首帧已显示（只有 logo 占位）：把真正的界面树放到下一轮空闲时再挂，
                    // 这样「点击 → 看到 logo」是瞬间的，重活（MainView + 布局）在之后 1~2 秒完成。
                    Avalonia.Threading.Dispatcher.UIThread.Post(
                        () =>
                        {
                            try
                            {
                                StartupTrace.Mark("MainView build start");
                                var view = new MainView { DataContext = viewModel };
                                window.SetContent(view);
                                StartupTrace.Mark("MainView attached");
                            }
                            catch (Exception ex)
                            {
                                ShowStartupFailure(ex);
                            }
                        },
                        Avalonia.Threading.DispatcherPriority.Background);
                };
                desktop.MainWindow = window;
                StartupTrace.Mark("after new MainWindow");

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
                // 先挂一个很轻的根（只有 logo 占位），首帧立刻出来；
                // 真正的 MainView（几百个控件、布局重）在下一轮空闲时再挂。
                var root = new AppRoot();
                root.AttachedToVisualTree += (_, _) =>
                    viewModel.AttachStorageProvider(TopLevel.GetTopLevel(root)?.StorageProvider);
                singleView.MainView = root;

                Avalonia.Threading.Dispatcher.UIThread.Post(
                    () =>
                    {
                        try
                        {
                            StartupTrace.Mark("MainView build start");
                            var view = new MainView { DataContext = viewModel };
                            root.ShowMain(view);
                            StartupTrace.Mark("MainView attached");
                        }
                        catch (Exception ex)
                        {
                            ShowStartupFailure(ex);
                        }
                    },
                    Avalonia.Threading.DispatcherPriority.Background);
                break;
            }
        }

        // 启动即打印构建标识：控制台 / 日志都能确认跑的是哪一版
        Console.WriteLine($"[JaSeq] {BuildInfo.Text}");
        AppLog.Info($"[JaSeq] 启动 {BuildInfo.Text}");

        base.OnFrameworkInitializationCompleted();
        StartupTrace.Mark("after base.OnFrameworkInitializationCompleted");

        // 配置已载入，再按用户设置的组合注册全局热键（之前是在载入前注册，永远用的默认值）
        try
        {
            InitializeRuntime(viewModel);
        }
        catch (Exception ex)
        {
            ShowStartupFailure(ex);
        }
    }

    /// <summary>启动后的初始化（读配置、注册热键、首屏刷新）。异常不再让应用直接闪退。</summary>
    private static void InitializeRuntime(MainViewModel viewModel)
    {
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
        // 移动端先让首帧出来，再在空闲时拉数据：冷启动更跟手
        if (OperatingSystem.IsAndroid() || OperatingSystem.IsIOS() || OperatingSystem.IsBrowser())
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(
                () => _ = viewModel.InitializeAsync(),
                Avalonia.Threading.DispatcherPriority.ApplicationIdle);
        }
        else
        {
            _ = viewModel.InitializeAsync();
        }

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

    /// <summary>
    /// 启动失败兜底：不再静默闪退，而是把异常写进日志文件并把堆栈显示在界面上（手机上没有 logcat 也能看到原因）。
    /// </summary>
    private void ShowStartupFailure(Exception ex)
    {
        AppLog.Error("启动失败", ex);

        var path = TryWriteCrashLog(ex);
        var text = "启动失败\n\n" + ex + (path is null ? string.Empty : "\n\n日志已写入：" + path);

        try
        {
            if (ApplicationLifetime is ISingleViewApplicationLifetime singleView)
            {
                singleView.MainView = new Avalonia.Controls.Border
                {
                    Padding = new Avalonia.Thickness(16),
                    Child = new Avalonia.Controls.ScrollViewer
                    {
                        Content = new Avalonia.Controls.SelectableTextBlock
                        {
                            Text = text,
                            FontSize = 11,
                            TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                        },
                    },
                };
            }
            else if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                desktop.MainWindow = new MainWindow
                {
                    Width = 900,
                    Height = 600,
                    Content = new Avalonia.Controls.SelectableTextBlock
                    {
                        Text = text,
                        Margin = new Avalonia.Thickness(16),
                        TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                    },
                };
            }
        }
        catch
        {
            // 兜底界面都建不出来时，至少日志里有记录
        }
    }

    /// <summary>把崩溃信息写到可写目录（Android 上是应用私有 files 目录）。</summary>
    private static string? TryWriteCrashLog(Exception ex)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Personal), "logs");
            Directory.CreateDirectory(dir);
            var file = Path.Combine(dir, "crash-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".log");
            File.WriteAllText(file, ex.ToString() + Environment.NewLine + "--- " + BuildInfo.Text);
            return file;
        }
        catch
        {
            return null;
        }
    }
}
