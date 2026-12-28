// ********************************************
//  ClassName：       MonitorHost.cs
//  CreateTime：      2026-11-30  21:30
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-03  10:05
//  UpdateAuthor：    DeepSeek
// ********************************************

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using StockLab.UI.ViewModels;

namespace StockLab.UI.Views;

/// <summary>
/// 三种展示形态互斥切换：主窗口 / 浮窗 / 大屏，同一时刻只显示一个。
/// 进入浮窗或大屏时主窗口隐藏（不是关闭），退出监测窗口时主窗口自动回来，
/// 这样就不会出现「关掉主窗口导致浮窗卡死」。
/// </summary>
public static class MonitorHost
{
    private static MonitorWindow? _screen;

    private static FloatingWindow? _floating;

    /// <summary>桌面端才支持独立窗口（Web / Android 上按钮会自动隐藏）。</summary>
    public static bool IsSupported =>
        Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime;

    /// <summary>当前是否处于监测形态（浮窗或大屏）。</summary>
    public static bool IsMonitorMode => _floating is not null || IsScreenVisible;

    /// <summary>浮窗是否正在显示。</summary>
    public static bool IsFloatingVisible => _floating is { IsVisible: true };

    /// <summary>浮窗最后一次可见时的位置（隐藏 / 切换后复用，避免回到默认位置）。</summary>
    public static PixelPoint? LastFloatingPosition { get; set; }

    /// <summary>大屏是否正在显示。</summary>
    public static bool IsScreenVisible => _screen is { IsVisible: true };

    private static Window? MainWindow =>
        (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.MainWindow;

    /// <summary>进入监测形态：隐藏主窗口。</summary>
    private static void HideMain()
    {
        var main = MainWindow;
        if (main is { IsVisible: true })
        {
            main.Hide();
        }
    }

    /// <summary>退出监测形态：主窗口回来。</summary>
    private static void ShowMain()
    {
        var main = MainWindow;
        if (main is null)
        {
            return;
        }

        if (!main.IsVisible)
        {
            main.Show();
        }

        main.Activate();
    }

    /// <summary>打开大屏监测（已打开则激活），并隐藏主窗口。</summary>
    public static void ShowScreen(PortfolioViewModel viewModel)
    {
        if (!IsSupported)
        {
            return;
        }

        if (_screen is { IsVisible: true })
        {
            _screen.Activate();
            return;
        }

        _switching = true;
        _screen = new MonitorWindow { DataContext = viewModel };
        _screen.Closed += (_, _) =>
        {
            _screen = null;
            if (!_exiting && !_switching && !IsMonitorMode)
            {
                ShowMain();
            }
        };

        _screen.Show();
        _screen.Activate();
        HideMain();
        CloseFloating();
        _switching = false;
    }

    /// <summary>打开浮窗监测（已打开则激活），并隐藏主窗口。</summary>
    public static void ShowFloating(PortfolioViewModel viewModel)
    {
        if (!IsSupported)
        {
            return;
        }

        if (_floating is { } existing)
        {
            existing.Topmost = true;
            existing.Show();
            existing.Activate();
            HideMain();
            return;
        }

        _switching = true;
        _floating = new FloatingWindow { DataContext = viewModel };
        _floating.Closed += (_, _) =>
        {
            _floating = null;
            if (!_exiting && !_switching && !IsMonitorMode)
            {
                ShowMain();
            }
        };

        _floating.Show();
        _floating.Activate();
        HideMain();
        CloseScreen();
        _switching = false;
        FloatingVisibilityChanged?.Invoke(true);
    }

    /// <summary>关闭大屏（主窗口会被带回前台）。</summary>
    public static void CloseScreen() => _screen?.Close();

    /// <summary>关闭浮窗（主窗口会被带回前台）。</summary>
    public static void CloseFloating()
    {
        if (_floating is { } floating)
        {
            LastFloatingPosition = floating.Position;
        }

        _floating?.Close();
    }

    /// <summary>切回主窗口。</summary>
    public static void BackToMain()
    {
        CloseFloating();
        CloseScreen();
        ShowMain();
    }

    /// <summary>切换浮窗显示 / 隐藏（全局热键调用）。</summary>
    /// <summary>当前正在展示的形态（大屏 / 主窗口 / 浮窗）。</summary>
    public enum DisplayMode
    {
        /// <summary>主窗口。</summary>
        Main,

        /// <summary>浮窗。</summary>
        Floating,

        /// <summary>大屏。</summary>
        Screen,
    }

    private static DisplayMode _currentMode = DisplayMode.Main;

    /// <summary>当前形态：以可见窗口为准，全部隐藏时沿用上一次。</summary>
    private static DisplayMode ResolveMode()
    {
        if (_floating is { IsVisible: true })
        {
            _currentMode = DisplayMode.Floating;
        }
        else if (_screen is { IsVisible: true })
        {
            _currentMode = DisplayMode.Screen;
        }
        else if (MainWindow is { IsVisible: true })
        {
            _currentMode = DisplayMode.Main;
        }

        return _currentMode;
    }

    /// <summary>
    /// 快捷键行为：对「当前形态的窗口」做置顶 / 最小化切换。
    /// 不切换形态、不把主窗口拉出来——浮窗态按快捷键就只影响浮窗。
    /// </summary>
    public static void ToggleActiveWindow(PortfolioViewModel viewModel)
    {
        var mode = ResolveMode();
        var window = WindowOf(mode);

        if (window is null)
        {
            ShowMain();
            _currentMode = DisplayMode.Main;
            return;
        }

        if (window.IsVisible)
        {
            if (window is FloatingWindow fw) { LastFloatingPosition = fw.Position; }
            window.Hide();

            // 隐藏浮窗/大屏时，Avalonia 可能把主窗口重新显示出来，这里再压一次
            if (mode != DisplayMode.Main)
            {
                MainWindow?.Hide();
            }

            return;
        }

        if (mode != DisplayMode.Main)
        {
            var main = MainWindow;
            if (main is { IsVisible: true })
            {
                main.Hide();
            }
        }

        window.Show();

        if (mode == DisplayMode.Floating)
        {
            window.Topmost = true;
        }

        window.Activate();
    }

    private static Window? WindowOf(DisplayMode mode) => mode switch
    {
        DisplayMode.Floating => _floating,
        DisplayMode.Screen => _screen,
        _ => MainWindow,
    };

    /// <summary>外部唤醒（重复启动第二个实例时调用）：把主窗口拉回前台。</summary>
    public static void WakeUp()
    {
        ShowMain();
        _currentMode = DisplayMode.Main;
    }
    /// <summary>热键动作：只切换浮窗显隐，不退出监测形态。</summary>
    public enum ToggleAction
    {
        /// <summary>显示浮窗（并置顶）。</summary>
        Show,

        /// <summary>隐藏浮窗。</summary>
        Hide,
    }

    /// <summary>根据浮窗当前状态决定热键行为（纯函数，便于单测）。</summary>
    public static ToggleAction NextToggleAction(bool floatingExists, bool floatingVisible) =>
        floatingExists && floatingVisible ? ToggleAction.Hide : ToggleAction.Show;

    public static void ToggleFloating(PortfolioViewModel viewModel)
    {
        // 目的就是「置顶显示 / 隐藏」这一个开关，绝不能把浮窗关掉（关掉等于退出监测形态）
        var action = NextToggleAction(_floating is not null, _floating is { IsVisible: true });
        if (action == ToggleAction.Hide && _floating is { } visible)
        {
            LastFloatingPosition = visible.Position;
            visible.Hide();

            // 隐藏浮窗后主窗口回来：三形态互斥，任何时候都至少有一个窗口在手
            ShowMain();
            FloatingVisibilityChanged?.Invoke(false);
            return;
        }

        ShowFloating(viewModel);
    }

    /// <summary>两个监测窗口都关闭（应用退出时调用）。</summary>
    public static void CloseAll()
    {
        _exiting = true;

        var screen = _screen;
        var floating = _floating;
        _screen = null;
        _floating = null;

        screen?.Close();
        floating?.Close();
    }

    /// <summary>浮窗显隐变化（供界面提示）。</summary>
    public static event Action<bool>? FloatingVisibilityChanged;

    private static bool _exiting;

    private static bool _switching;
}
