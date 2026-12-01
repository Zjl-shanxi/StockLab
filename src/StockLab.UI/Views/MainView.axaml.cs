// ********************************************
//  ClassName：       MainView.axaml.cs
//  CreateTime：      2026-11-30  18:12
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  18:52
//  UpdateAuthor：    DeepSeek
// ********************************************

using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using StockLab.UI.ViewModels;

namespace StockLab.UI.Views;

/// <summary>
/// 主界面。负责窄屏自适应（参数面板变为抽屉）与快捷按钮的事件转发，
/// 业务状态全部由 <see cref="MainViewModel"/> 承载。
/// </summary>
public partial class MainView : UserControl
{
    /// <summary>低于该宽度时切换为单列 + 抽屉布局。</summary>
    private const double CompactWidth = 1140d;

    private bool _compact;

    private MainViewModel? _viewModel;

    public MainView()
    {
        InitializeComponent();
        SizeChanged += (_, e) => ApplyLayout(e.NewSize.Width);
    }

    /// <inheritdoc />
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        AttachViewModel();
        ApplyLayout(Bounds.Width);
    }

    private void AttachViewModel()
    {
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        }

        _viewModel = DataContext as MainViewModel;

        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        }

        UpdateSidebarVisibility();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.IsSidebarOpen) or nameof(MainViewModel.IsBacktestPage) or nameof(MainViewModel.IsPortfolioPage))
        {
            UpdateSidebarVisibility();
        }
    }

    /// <summary>按可用宽度切换「双列 / 单列抽屉」布局。</summary>
    private void ApplyLayout(double width)
    {
        if (width <= 0)
        {
            return;
        }

        var compact = width < CompactWidth;
        if (_compact == compact && Body.ColumnDefinitions.Count == (compact ? 1 : 2))
        {
            return;
        }

        _compact = compact;

        if (compact)
        {
            Body.ColumnDefinitions = new ColumnDefinitions("*");
            Body.RowDefinitions = new RowDefinitions("*");

            Grid.SetColumn(ContentScroll, 0);
            Grid.SetRow(ContentScroll, 0);
            Grid.SetColumn(SidebarHost, 0);
            Grid.SetRow(SidebarHost, 0);
            SidebarHost.ZIndex = 10;

            SidebarHost.Width = Math.Min(364d, Math.Max(300d, width - 56d));
            SidebarHost.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
            SidebarHost.BoxShadow = BoxShadows.Parse("16 0 56 0 #A0000000");

            ParamButton.IsVisible = true;
            Grid.SetColumnSpan(Scrim, 1);
            Scrim.ZIndex = 5;
        }
        else
        {
            Body.ColumnDefinitions = new ColumnDefinitions("376,*");
            Body.RowDefinitions = new RowDefinitions("*");

            Grid.SetColumn(ContentScroll, 1);
            Grid.SetRow(ContentScroll, 0);
            Grid.SetColumn(SidebarHost, 0);
            Grid.SetRow(SidebarHost, 0);
            SidebarHost.ZIndex = 0;

            SidebarHost.Width = double.NaN;
            SidebarHost.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch;
            SidebarHost.BoxShadow = default;

            ParamButton.IsVisible = false;
            Grid.SetColumnSpan(Scrim, 2);
        }

        UpdateSidebarVisibility();
    }

    private void UpdateSidebarVisibility()
    {
        var open = _viewModel?.IsSidebarOpen == true;
        var isBacktest = _viewModel?.IsBacktestPage ?? true;

        SidebarHost.IsVisible = isBacktest && (!_compact || open);
        Scrim.IsVisible = _compact && open && isBacktest;

        // 窄屏顶栏放不下状态胶囊，隐藏以免与「参数设置」按钮重叠
        StatusHost.IsVisible = isBacktest && !_compact;
    }

    private void OnScrimPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.IsSidebarOpen = false;
        }
    }

    private void OnQuickRangeClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string key } && DataContext is MainViewModel viewModel)
        {
            viewModel.ApplyQuickRange(key);
        }
    }

    private void OnPresetClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string key } && DataContext is MainViewModel viewModel)
        {
            viewModel.ApplyPreset(key);
        }
    }

    /// <summary>回车即添加自选股。</summary>
    private void OnNewSymbolKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || DataContext is not MainViewModel viewModel)
        {
            return;
        }

        viewModel.AddSymbol();
        e.Handled = true;
    }

    /// <summary>点击对比表某一行，切换下方明细。</summary>
    private void OnCompareRowClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: CompareRow row } && DataContext is MainViewModel viewModel)
        {
            viewModel.LoadDetail(row.Symbol);
        }
    }

    /// <summary>移除自选股。</summary>
    private void OnRemoveWatchlistClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: WatchlistItem item } && DataContext is MainViewModel viewModel)
        {
            viewModel.RemoveSymbol(item);
        }
    }
    // ==================== 自绘窗体的标题栏交互 ====================

    private Window? Host => TopLevel.GetTopLevel(this) as Window;

    /// <summary>按住顶栏空白处拖动窗口（按钮上不触发）。</summary>
    private void OnTitleBarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (Host is not { } window || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        // 只有点在顶栏背景（而不是里面的按钮 / 输入框）时才拖动
        if (!ReferenceEquals(e.Source, sender))
        {
            return;
        }

        window.BeginMoveDrag(e);
    }

    /// <summary>双击顶栏在最大化 / 还原之间切换。</summary>
    private void OnTitleBarDoubleTapped(object? sender, TappedEventArgs e) => ToggleMaximize();

    private void OnMinimizeClick(object? sender, RoutedEventArgs e)
    {
        if (Host is { } window)
        {
            window.WindowState = WindowState.Minimized;
        }
    }

    private void OnMaximizeClick(object? sender, RoutedEventArgs e) => ToggleMaximize();

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Host?.Close();

    private void ToggleMaximize()
    {
        if (Host is { } window)
        {
            window.WindowState = window.WindowState == WindowState.Maximized
                ? WindowState.Normal
                : WindowState.Maximized;
        }
    }
}
