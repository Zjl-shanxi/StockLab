// ********************************************
//  ClassName：       FloatingWindow.axaml.cs
//  CreateTime：      2026-11-30  21:26
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-01  01:48
//  UpdateAuthor：    DeepSeek
// ********************************************

using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using StockLab.UI.Common;
using StockLab.UI.ViewModels;

namespace StockLab.UI.Views;

/// <summary>
/// 浮窗监测：置顶无边框小窗，可拖动、可缩放内容，支持「列表」与「单只轮播」两种模式。
/// </summary>
public partial class FloatingWindow : Window
{
    private readonly DispatcherTimer _rollTimer;

    private bool _rolling;

    private int _rollIndex;

    private PortfolioViewModel? _hookedViewModel;

    public FloatingWindow()
    {
        InitializeComponent();

        // 标题栏 / 窗口背景跟随当前主题
        Opened += (_, _) => ThemeManager.Track(this);

        _rollTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _rollTimer.Tick += (_, _) => AdvanceRolling();

        DataContextChanged += (_, _) => HookViewModel();
        // 只在第一次显示时定位；之后隐藏再显示沿用上次位置
        Opened += (_, _) => ApplyInitialPosition();
        PositionChanged += (_, _) => MonitorHost.LastFloatingPosition = Position;
        Closed += (_, _) =>
        {
            _rollTimer.Stop();
            // 窗口关闭后必须退订共享的 PortfolioViewModel，否则反复开合浮窗会残留窗口实例与轮播回调。
            DetachViewModel();
        };
    }

    private PortfolioViewModel? ViewModel => DataContext as PortfolioViewModel;

    private bool _positioned;

    /// <summary>首次显示：优先用上次位置，其次贴到屏幕右上角。</summary>
    private void ApplyInitialPosition()
    {
        if (_positioned)
        {
            return;
        }

        _positioned = true;

        if (MonitorHost.LastFloatingPosition is { } saved && IsOnVisibleScreen(saved))
        {
            Position = saved;
            return;
        }

        PositionOnScreen();
        MonitorHost.LastFloatingPosition = Position;
    }

    /// <summary>坐标是否落在某个屏幕工作区内（换显示器 / 改分辨率时回退默认位置）。</summary>
    private bool IsOnVisibleScreen(PixelPoint point)
    {
        foreach (var screen in Screens.All)
        {
            var area = screen.WorkingArea;
            if (point.X >= area.X - 40 && point.X <= area.Right - 60
                && point.Y >= area.Y - 20 && point.Y <= area.Bottom - 60)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>贴到屏幕右上角，避免遮挡主界面标题。</summary>
    private void PositionOnScreen()
    {
        var screen = Screens.Primary;
        if (screen is null)
        {
            return;
        }

        var scaling = screen.Scaling <= 0 ? 1d : screen.Scaling;
        var width = (int)(Width * scaling);
        var left = Math.Max(screen.WorkingArea.X, screen.WorkingArea.Right - width - 24);
        Position = new PixelPoint(left, screen.WorkingArea.Y + 88);
    }

    private void HookViewModel()
    {
        if (ReferenceEquals(_hookedViewModel, ViewModel))
        {
            RefreshRolling();
            return;
        }

        DetachViewModel();
        if (ViewModel is { } viewModel)
        {
            viewModel.PropertyChanged += OnViewModelPropertyChanged;
            _hookedViewModel = viewModel;
        }

        RefreshRolling();
    }

    private void DetachViewModel()
    {
        if (_hookedViewModel is not null)
        {
            _hookedViewModel.PropertyChanged -= OnViewModelPropertyChanged;
            _hookedViewModel = null;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PortfolioViewModel.LastUpdatedText) && _rolling)
        {
            RefreshRolling();
        }
    }

    /// <summary>拖动标题栏移动窗口。</summary>
    private void OnTitleBarPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            BeginMoveDrag(e);
        }
    }

    /// <summary>列表 / 轮播切换。</summary>
    private void OnModeClick(object? sender, RoutedEventArgs e)
    {
        _rolling = !_rolling;
        ListPanel.IsVisible = !_rolling;
        RollingPanel.IsVisible = _rolling;

        if (_rolling)
        {
            _rollIndex = 0;
            _rollTimer.Start();
            RefreshRolling();
        }
        else
        {
            _rollTimer.Stop();
        }
    }

    private void AdvanceRolling()
    {
        var rows = ViewModel?.Rows;
        if (rows is null || rows.Count == 0)
        {
            RefreshRolling();
            return;
        }

        _rollIndex = (_rollIndex + 1) % rows.Count;
        RefreshRolling();
    }

    private void RefreshRolling()
    {
        var rows = ViewModel?.Rows;
        if (rows is null || rows.Count == 0)
        {
            RollingName.Text = "暂无持仓";
            RollingCode.Text = string.Empty;
            RollingPage.Text = "0/0";
            RollingPrice.Text = "—";
            RollingChange.Text = string.Empty;
            RollingProfit.Text = "—";
            RollingDeviation.Text = string.Empty;
            return;
        }

        if (_rollIndex >= rows.Count)
        {
            _rollIndex = 0;
        }

        var row = rows[_rollIndex];
        RollingName.Text = row.Name;
        RollingCode.Text = row.Symbol.ToUpperInvariant();
        RollingPage.Text = $"{_rollIndex + 1}/{rows.Count}";
        RollingPrice.Text = row.PriceText;
        RollingChange.Text = row.ChangeText;
        RollingChange.Foreground = row.ChangeBrush;
        RollingProfit.Text = row.ProfitText;
        RollingProfit.Foreground = row.ProfitBrush;
        RollingDeviation.Text = row.DeviationText;
        RollingDeviation.Foreground = row.DeviationBrush;
    }

    /// <summary>还原主程序：关掉浮窗，把主窗口带回前台（子窗口之间不再互切）。</summary>
    private void OnMainClick(object? sender, RoutedEventArgs e) => MonitorHost.BackToMain();

    private void OnCloseClick(object? sender, RoutedEventArgs e) => MonitorHost.BackToMain();
}
