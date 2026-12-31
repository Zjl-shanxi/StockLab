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
using Avalonia.Threading;
using Avalonia.VisualTree;
using LuminaUI.Controls;
using StockLab.UI.ViewModels;

namespace StockLab.UI.Views;

/// <summary>
/// 主界面。负责窄屏自适应（参数面板变为抽屉）与快捷按钮的事件转发，
/// 业务状态全部由 <see cref="MainViewModel"/> 承载。
/// </summary>
public partial class MainView : UserControl
{
    /// <summary>低于该宽度时回测页参数区切换为单列 + 抽屉布局。</summary>
    private const double CompactWidth = 1140d;

    /// <summary>达到该宽度时展开 LuminaShell 侧边导航，否则收成 64px 图标栏。</summary>
    private const double ExpandedPaneWidth = 1500d;

    private bool _compact;

    private bool _paneModeApplied;

    private bool _paneExpanded;

    private MainViewModel? _viewModel;

    private TopLevel? _hookedTopLevel;

    public MainView()
    {
        InitializeComponent();
        SizeChanged += (_, e) => ApplyLayout(e.NewSize.Width);
        Loaded += (_, _) => RepairShellMenuChrome();
        AppShell.PropertyChanged += (_, e) =>
        {
            if (e.Property == LuminaShell.IsMenuOpenProperty
                || e.Property == LuminaShell.IsCompactMenuEnabledProperty)
            {
                Dispatcher.UIThread.Post(RepairShellMenuChrome, DispatcherPriority.Loaded);
            }
        };
    }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        // Android 14 的预测式返回键由 AvaloniaActivity 的 OnBackPressedDispatcher → TopLevel.BackRequested 触发，
        // 不会调用 Activity.OnBackPressed override；这里订阅 BackRequested 才是 API 33+ 真正可达的路径。
        _hookedTopLevel = TopLevel.GetTopLevel(this);
        if (_hookedTopLevel is not null)
        {
            _hookedTopLevel.BackRequested += OnTopLevelBackRequested;
        }
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_hookedTopLevel is not null)
        {
            _hookedTopLevel.BackRequested -= OnTopLevelBackRequested;
            _hookedTopLevel = null;
        }

        base.OnDetachedFromVisualTree(e);
    }

    private void OnTopLevelBackRequested(object? sender, RoutedEventArgs e)
    {
        if (TryHandleBack())
        {
            e.Handled = true;
        }
    }

    /// <summary>
    /// Android 系统返回键（也便于其它单视图宿主复用）：先收抽屉 / 回测参数面板，再回持仓首页；
    /// 已在持仓首页且无浮层时返回 false，由宿主交给系统默认行为（退出到桌面）。
    /// </summary>
    public bool TryHandleBack()
    {
        if (AppShell.EffectiveIsMenuOpen && AppShell.IsCompactMenuEnabled)
        {
            AppShell.IsMenuOpen = false;
            return true;
        }

        if (_viewModel is null)
        {
            return false;
        }

        if (_viewModel.IsSidebarOpen)
        {
            _viewModel.IsSidebarOpen = false;
            return true;
        }

        var portfolioView = this.GetVisualDescendants().OfType<PortfolioView>().FirstOrDefault();
        if (portfolioView is not null && portfolioView.TryCloseMobileSidebar())
        {
            return true;
        }

        if (!_viewModel.IsPortfolioPage)
        {
            _viewModel.ShowPortfolioCommand.Execute(null);
            return true;
        }

        return false;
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
        EnsurePages();
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(MainViewModel.IsSidebarOpen) or nameof(MainViewModel.IsBacktestPage) or nameof(MainViewModel.IsPortfolioPage))
        {
            UpdateSidebarVisibility();
        }

        if (e.PropertyName is nameof(MainViewModel.IsSettingsPage)
            or nameof(MainViewModel.IsSectorPage)
            or nameof(MainViewModel.IsMobileLadder)
            or nameof(MainViewModel.IsDesktopLadder)
            or nameof(MainViewModel.IsMobilePortfolio)
            or nameof(MainViewModel.IsDesktopPortfolio)
            or nameof(MainViewModel.IsMobileLayout))
        {
            EnsurePages();
        }
    }

    /// <summary>
    ///     按需创建页面视图：冷启动时只构建当前可见的那一页（其余页首次打开再建），
    ///     避免启动时把 5 个页面（含 1500 行的桌面持仓页）全部实例化、布局一遍。
    /// </summary>
    private void EnsurePages()
    {
        if (_viewModel is not { } vm)
        {
            return;
        }

        if (vm.IsSettingsPage && SettingsPageHost.Children.Count == 0)
        {
            SettingsPageHost.Children.Add(new SettingsView { DataContext = vm.Settings });
        }

        if (vm.IsSectorPage && SectorAnalysisHost.Children.Count == 0)
        {
            SectorAnalysisHost.Children.Add(new SectorAnalysisView { DataContext = vm.Sector });
        }

        if (vm.IsMobileLadder && MobileLadderHost.Children.Count == 0)
        {
            MobileLadderHost.Children.Add(new MobileLadderView { DataContext = vm.Portfolio });
        }

        if (vm.IsDesktopLadder && DesktopLadderHost.Children.Count == 0)
        {
            DesktopLadderHost.Children.Add(new ScrollViewer
            {
                HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                Content = new LadderView { MinWidth = 760, DataContext = vm.Portfolio },
            });
        }

        if (vm.IsPortfolioPage && DesktopPortfolioHost.Children.Count == 0)
        {
            DesktopPortfolioHost.Children.Add(new PortfolioView { DataContext = vm.Portfolio });
        }
    }

    /// <summary>按可用宽度切换「双列 / 单列抽屉」布局。</summary>
    private void ApplyLayout(double width)
    {
        if (width <= 0)
        {
            return;
        }

        // 手机竖屏（< 768）走单列移动布局；与 LuminaShell 的抽屉断点保持一致
        var mobile = width < 768d;
        if (_viewModel is not null && _viewModel.IsMobileLayout != mobile)
        {
            _viewModel.IsMobileLayout = mobile;
        }

        var expandPane = width >= ExpandedPaneWidth;
        if (!_paneModeApplied || expandPane != _paneExpanded)
        {
            _paneModeApplied = true;
            _paneExpanded = expandPane;
            AppShell.IsCompactMenuEnabled = !expandPane;
            AppShell.IsMenuOpen = expandPane;
            Dispatcher.UIThread.Post(RepairShellMenuChrome, DispatcherPriority.Loaded);
        }

        var compact = width < CompactWidth;
        if (_compact == compact)
        {
            UpdateSidebarVisibility();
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

            SidebarHost.Width = width < 768d ? width : Math.Min(364d, Math.Max(300d, width - 56d));
            SidebarHost.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
            SidebarHost.BoxShadow = BoxShadows.Parse("16 0 56 0 #A0000000");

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

            Grid.SetColumnSpan(Scrim, 2);
        }

        UpdateSidebarVisibility();
    }

    /// <summary>
    /// LuminaUI 0.7.0 的 Shell 模板里，菜单头/脚带有
    /// <c>Border#PART_MenuHeader[IsVisible=False]</c> 的自锁定样式：模板初次应用时
    /// <c>MenuHeader</c> 尚未赋值，会把 IsVisible 锁在 False。这里在模板落地后
    /// 用本地值纠正一次；仅当外壳确实展开菜单时才修复，收起 / 窄屏抽屉不受影响。
    /// </summary>
    private void RepairShellMenuChrome()
    {
        if (!AppShell.EffectiveIsMenuOpen)
        {
            return;
        }

        foreach (var name in new[] { "PART_MenuHeader", "PART_MenuFooter" })
        {
            var part = this.GetVisualDescendants()
                .OfType<Control>()
                .FirstOrDefault(control => control.Name == name);
            if (part is { IsVisible: false })
            {
                part.SetCurrentValue(IsVisibleProperty, true);
            }
        }
    }

    private void UpdateSidebarVisibility()
    {
        var open = _viewModel?.IsSidebarOpen == true;
        var isBacktest = _viewModel?.IsBacktestPage ?? true;

        SidebarHost.IsVisible = isBacktest && (!_compact || open);
        Scrim.IsVisible = _compact && open && isBacktest;
        ParamButton.IsVisible = isBacktest && _compact;
    }

    private void OnScrimPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_viewModel is not null)
        {
            _viewModel.IsSidebarOpen = false;
        }
    }

    /// <summary>手机抽屉里点完导航项立即收起，直接看到目标页面。</summary>
    private void OnNavigationSelectionChanged(object? sender, RoutedEventArgs e)
    {
        if (Bounds.Width < 768d)
        {
            AppShell.IsMenuOpen = false;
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

    /// <summary>关闭全局「配置未保存」错误条。</summary>
    private void OnDismissSettingsErrorClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel)
        {
            viewModel.DismissSettingsError();
        }
    }
}
