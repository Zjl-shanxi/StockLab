// ********************************************
//  ClassName：       MonitorHost.cs
//  CreateTime：      2026-11-30  21:30
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-01  01:52
//  UpdateAuthor：    DeepSeek
// ********************************************

using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using StockLab.UI.ViewModels;

namespace StockLab.UI.Views;

/// <summary>
/// 大屏 / 浮窗的窗口管理：同一时刻只保留一个监测窗口，互斥切换。
/// </summary>
public static class MonitorHost
{
    private static MonitorWindow? _screen;

    private static FloatingWindow? _floating;

    /// <summary>桌面端才支持独立窗口（Web / Android 上按钮会自动隐藏）。</summary>
    public static bool IsSupported =>
        Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime;

    /// <summary>打开大屏监测（已打开则激活）。</summary>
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

        CloseFloating();

        _screen = new MonitorWindow { DataContext = viewModel };
        _screen.Closed += (_, _) => _screen = null;
        _screen.Show();
        _screen.Activate();
    }

    /// <summary>打开浮窗监测（已打开则激活）。</summary>
    public static void ShowFloating(PortfolioViewModel viewModel)
    {
        if (!IsSupported)
        {
            return;
        }

        if (_floating is { IsVisible: true })
        {
            _floating.Activate();
            return;
        }

        CloseScreen();

        _floating = new FloatingWindow { DataContext = viewModel };
        _floating.Closed += (_, _) => _floating = null;
        _floating.Show();
        _floating.Activate();
    }

    /// <summary>关闭大屏。</summary>
    public static void CloseScreen()
    {
        _screen?.Close();
        _screen = null;
    }

    /// <summary>关闭浮窗。</summary>
    public static void CloseFloating()
    {
        _floating?.Close();
        _floating = null;
    }

    /// <summary>两个监测窗口都关闭（主窗口退出时调用）。</summary>
    public static void CloseAll()
    {
        CloseScreen();
        CloseFloating();
    }
}
