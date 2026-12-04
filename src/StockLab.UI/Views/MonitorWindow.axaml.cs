// ********************************************
//  ClassName：       MonitorWindow.axaml.cs
//  CreateTime：      2026-11-30  21:20
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-01  01:40
//  UpdateAuthor：    DeepSeek
// ********************************************

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using StockLab.UI.Common;
using StockLab.UI.ViewModels;

namespace StockLab.UI.Views;

/// <summary>
/// 大屏监测：全屏、无边框、大字排版，适合放在副屏 / 电视上常驻盯盘。
/// </summary>
public partial class MonitorWindow : Window
{
    private readonly DispatcherTimer _clockTimer;

    public MonitorWindow()
    {
        InitializeComponent();

        // 标题栏 / 窗口背景跟随当前主题
        Opened += (_, _) => ThemeManager.Track(this);

        _clockTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _clockTimer.Tick += (_, _) => ClockText.Text = DateTime.Now.ToString("HH:mm:ss");
        ClockText.Text = DateTime.Now.ToString("HH:mm:ss");
        _clockTimer.Start();

        KeyDown += OnKeyDown;
        Closed += (_, _) => _clockTimer.Stop();
    }

    /// <summary>Esc 关闭，F11 在最大化 / 窗口化之间切换。</summary>
    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        switch (e.Key)
        {
            case Key.Escape:
                MonitorHost.BackToMain();
                e.Handled = true;
                break;
            case Key.F11:
                WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
                e.Handled = true;
                break;
        }
    }

    private void OnRefreshClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PortfolioViewModel viewModel)
        {
            viewModel.RefreshQuoteCommand.Execute(null);
        }
    }

    private void OnToggleMonitorClick(object? sender, RoutedEventArgs e) =>
        (DataContext as PortfolioViewModel)?.ToggleMonitorCommand.Execute(null);

    private void OnFloatingClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PortfolioViewModel viewModel)
        {
            MonitorHost.ShowFloating(viewModel);
        }

        Close();
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => MonitorHost.BackToMain();
}
