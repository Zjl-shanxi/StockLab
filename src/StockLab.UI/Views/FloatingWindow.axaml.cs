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

    public FloatingWindow()
    {
        InitializeComponent();

        // 标题栏 / 窗口背景跟随当前主题
        Opened += (_, _) => ThemeManager.Track(this);

        _rollTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _rollTimer.Tick += (_, _) => AdvanceRolling();

        DataContextChanged += (_, _) => HookViewModel();
        Opened += (_, _) => PositionOnScreen();
        Closed += (_, _) => _rollTimer.Stop();
    }

    private PortfolioViewModel? ViewModel => DataContext as PortfolioViewModel;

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
        if (ViewModel is { } viewModel)
        {
            viewModel.PropertyChanged += OnViewModelPropertyChanged;
        }

        RefreshRolling();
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

    private void OnScreenClick(object? sender, RoutedEventArgs e)
    {
        if (ViewModel is { } viewModel)
        {
            MonitorHost.ShowScreen(viewModel);
        }

        Close();
    }

    private void OnCloseClick(object? sender, RoutedEventArgs e) => MonitorHost.BackToMain();
}
