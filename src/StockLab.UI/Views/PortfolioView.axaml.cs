// ********************************************
//  ClassName：       PortfolioView.axaml.cs
//  CreateTime：      2026-11-30  22:34
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  22:38
//  UpdateAuthor：    DeepSeek
// ********************************************

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using StockLab.UI.ViewModels;

namespace StockLab.UI.Views;

/// <summary>
/// 持仓看板：左侧维护持仓与显示字段，右侧 KPI + 可配置字段的持仓表。
/// 窄屏（手机 / 平板）自动改为上下布局。
/// </summary>
public partial class PortfolioView : UserControl
{
    private const double CompactWidth = 1100d;

    private bool _compact;

    private bool _isNarrow;
    private bool _sidebarOpened;

    /// <summary>Android 返回键用：手机端侧面板（含折叠的持仓维护/参数区）打开时先关闭它。</summary>
    public bool TryCloseMobileSidebar()
    {
        if (!_sidebarOpened)
        {
            return false;
        }

        _sidebarOpened = false;
        SidePanel.IsVisible = false;
        SidebarToggle.Content = "☰ 面板";
        return true;
    }

    private bool _phoneLayout;

    private UniformGrid? _kpiPanel;

    private UniformGrid? _bookStatsPanel;

    private UniformGrid? _riskStatsPanel;

    private UniformGrid? _factorStatsPanel;

    private UniformGrid? _equityStatsPanel;

    private DispatcherTimer? _scrollIdleTimer;

    private static readonly string[] AnalysisTabs = { "factor", "risk", "detail", "book", "sector", "space", "research" };

    private string _analysisTab = "detail";

    /// <summary>窄屏阈值：小于此宽度把左侧维护栏折叠成抽屉。</summary>
    private const double NarrowWidth = 920;

    /// <inheritdoc />
    protected override void OnSizeChanged(SizeChangedEventArgs e)
    {
        base.OnSizeChanged(e);
        UpdateResponsive(e.NewSize.Width);
        ApplyPhoneLayout(e.NewSize.Width);
    }

    /// <summary>窄屏（手机 / 平板竖屏）时左栏折叠为覆盖式抽屉，卡片单列自适应。</summary>
    private void UpdateResponsive(double width)
    {
        if (width <= 0)
        {
            return;
        }

        var narrow = width < NarrowWidth;
        if (narrow == _isNarrow)
        {
            return;
        }

        _isNarrow = narrow;

        if (narrow)
        {
            Root.ColumnDefinitions = new ColumnDefinitions("*");
            SidePanel.Width = Math.Min(340, width * 0.86);
            SidePanel.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
            SidePanel.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch;
            SidePanel.ZIndex = 20;
            SidePanel.IsVisible = false;
            SidePanel.BoxShadow = Avalonia.Media.BoxShadows.Parse("0 0 28 0 #99000000");
            SidebarToggle.IsVisible = true;
            _sidebarOpened = false;
        }
        else
        {
            Root.ColumnDefinitions = new ColumnDefinitions("352,*");
            SidePanel.Width = double.NaN;
            SidePanel.ZIndex = 0;
            SidePanel.BoxShadow = default;
            SidePanel.IsVisible = true;
            SidebarToggle.IsVisible = false;
            _sidebarOpened = false;
        }
    }

    /// <summary>窄屏抽屉开关。</summary>
    private void OnSidebarToggleClick(object? sender, RoutedEventArgs e)
    {
        if (!_isNarrow)
        {
            return;
        }

        _sidebarOpened = !_sidebarOpened;
        SidePanel.IsVisible = _sidebarOpened;
        SidebarToggle.Content = _sidebarOpened ? "☰ 收起" : "☰ 面板";
    }

    /// <summary>手机悬浮「＋」：打开左侧编辑抽屉。</summary>
    private void OnMobileAddClick(object? sender, RoutedEventArgs e)
    {
        if (!_isNarrow)
        {
            return;
        }

        _sidebarOpened = true;
        SidePanel.IsVisible = true;
        SidebarToggle.Content = "☰ 收起";
    }

    /// <summary>大屏 / 浮窗是桌面宿主能力；手机（单视图宿主）隐藏按钮而不是点了没反应。</summary>
    private void UpdateDesktopOnlyActions()
    {
        var desktop = TopLevel.GetTopLevel(this) is Window;
        ScreenActionButton.IsVisible = desktop;
        FloatingActionButton.IsVisible = desktop;
    }

    /// <summary>
    /// 手机 / 窄屏重排：摘要动作改到下一行，KPI 从 3 列变 2 列，盘口统计从 4 列变 2 列。
    /// 宽屏保持原来的桌面布局。
    /// </summary>
    private void ApplyPhoneLayout(double width)
    {
        if (width <= 0)
        {
            return;
        }

        _kpiPanel ??= this.GetVisualDescendants().OfType<UniformGrid>().FirstOrDefault(g => g.Name == "KpiPanel");
        _bookStatsPanel ??= this.GetVisualDescendants().OfType<UniformGrid>().FirstOrDefault(g => g.Name == "BookStatsPanel");
        _riskStatsPanel ??= this.GetVisualDescendants().OfType<UniformGrid>().FirstOrDefault(g => g.Name == "RiskStatsPanel");
        _factorStatsPanel ??= this.GetVisualDescendants().OfType<UniformGrid>().FirstOrDefault(g => g.Name == "FactorStatsPanel");
        _equityStatsPanel ??= this.GetVisualDescendants().OfType<UniformGrid>().FirstOrDefault(g => g.Name == "EquityStatsPanel");
        var phone = width < 720d;
        if (_kpiPanel is not null)
        {
            _kpiPanel.Columns = phone ? 2 : 3;
        }

        if (_bookStatsPanel is not null)
        {
            _bookStatsPanel.Columns = phone ? 2 : 4;
        }

        // 风险指标 / 因子摘要：手机 2 列、桌面 3 列（以前是 WrapPanel + MinWidth，窄屏会掉成一列、半屏空白）
        if (_riskStatsPanel is not null)
        {
            _riskStatsPanel.Columns = phone ? 2 : 3;
        }

        if (_factorStatsPanel is not null)
        {
            _factorStatsPanel.Columns = phone ? 2 : 3;
        }

        // 组合净值复盘：4 个统计格在手机改成 2×2，避免「同期沪深300」「上涨交易日占比」被硬裁。
        if (_equityStatsPanel is not null)
        {
            _equityStatsPanel.Columns = phone ? 2 : 4;
        }

        MobileAddButton.IsVisible = phone;
        HoldingsHint.IsVisible = !phone;
        SectorSummaryHost.IsVisible = !phone;
        LayoutEditorPanel.Width = phone ? Math.Min(380d, Math.Max(280d, width - 24d)) : 380d;
        if (_phoneLayout == phone)
        {
            return;
        }

        _phoneLayout = phone;
        if (phone)
        {
            HeroGrid.ColumnDefinitions = new ColumnDefinitions("*");
            HeroGrid.RowDefinitions = new RowDefinitions("Auto,Auto");
            Grid.SetColumn(HeroActions, 0);
            Grid.SetRow(HeroActions, 1);
            HeroActions.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
            HeroActions.Margin = new Thickness(0, 10, 0, 0);
            HeroActionPanel.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
            HeroUpdatedText.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;

            DetailHeaderGrid.ColumnDefinitions = new ColumnDefinitions("*");
            DetailHeaderGrid.RowDefinitions = new RowDefinitions("Auto,Auto");
            Grid.SetColumn(DetailActions, 0);
            Grid.SetRow(DetailActions, 1);
            DetailActions.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
            DetailActions.Margin = new Thickness(0, 8, 0, 0);

            DetailFilterGrid.ColumnDefinitions = new ColumnDefinitions("*");
            DetailFilterGrid.RowDefinitions = new RowDefinitions("Auto,Auto");
            Grid.SetColumn(DetailMaHost, 0);
            Grid.SetRow(DetailMaHost, 1);
            DetailMaHost.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
            DetailMaHost.Margin = new Thickness(0, 6, 0, 0);
        }
        else
        {
            HeroGrid.ColumnDefinitions = new ColumnDefinitions("*,Auto");
            HeroGrid.RowDefinitions = new RowDefinitions("Auto");
            Grid.SetColumn(HeroActions, 1);
            Grid.SetRow(HeroActions, 0);
            HeroActions.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right;
            HeroActions.Margin = new Thickness(0);
            HeroActionPanel.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right;
            HeroUpdatedText.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right;

            DetailHeaderGrid.ColumnDefinitions = new ColumnDefinitions("*,Auto");
            DetailHeaderGrid.RowDefinitions = new RowDefinitions("Auto");
            Grid.SetColumn(DetailActions, 1);
            Grid.SetRow(DetailActions, 0);
            DetailActions.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right;
            DetailActions.Margin = new Thickness(0);

            DetailFilterGrid.ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto");
            DetailFilterGrid.RowDefinitions = new RowDefinitions("Auto");
            Grid.SetColumn(DetailMaHost, 2);
            Grid.SetRow(DetailMaHost, 0);
            DetailMaHost.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right;
            DetailMaHost.Margin = new Thickness(0);
        }
    }

    /// <summary>滚动时冻结行情重绘，停手 320ms 后补刷，避免手机滚动掉帧。</summary>
    private void HookMobileScrolling()
    {
        if (ContentScroll is null)
        {
            return;
        }

        ContentScroll.ScrollChanged += (_, _) =>
        {
            if (DataContext is not PortfolioViewModel vm)
            {
                return;
            }

            vm.SetUserScrolling(true);
            if (_scrollIdleTimer is null)
            {
                _scrollIdleTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(320) };
                _scrollIdleTimer.Tick += (_, _) =>
                {
                    _scrollIdleTimer?.Stop();
                    if (DataContext is PortfolioViewModel viewModel)
                    {
                        viewModel.SetUserScrolling(false);
                    }
                };
            }

            _scrollIdleTimer.Stop();
            _scrollIdleTimer.Start();
        };
        Common.ScrollFling.Attach(ContentScroll);
    }

    public PortfolioView()
    {
        InitializeComponent();
        SelectAnalysisTab(_analysisTab);
        SizeChanged += (_, e) => ApplyLayout(e.NewSize.Width);
        Loaded += (_, _) =>
        {
            HookCardLayout();
            HookChartView();
            ApplyPhoneLayout(Bounds.Width);
            UpdateDesktopOnlyActions();
        };
        LayoutUpdated += (_, _) =>
        {
            if (_kpiPanel is null || _bookStatsPanel is null
                || _riskStatsPanel is null || _factorStatsPanel is null || _equityStatsPanel is null)
            {
                ApplyPhoneLayout(Bounds.Width);
            }
        };
        DataContextChanged += (_, _) => HookCardLayout();
        HookScrollKeeper();
        HookMobileScrolling();
    }

    private void OnAnalysisTabClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id })
        {
            SelectAnalysisTab(id);
        }
    }

    /// <summary>切换分析面板的 Tab；只显示当前页，减少页面高度。</summary>
    private void SelectAnalysisTab(string id)
    {
        if (Array.IndexOf(AnalysisTabs, id) < 0)
        {
            return;
        }

        _analysisTab = id;
        foreach (var tab in AnalysisTabs)
        {
            var pane = this.FindControl<Control>("AnalysisPane_" + tab);
            if (pane is not null)
            {
                pane.IsVisible = tab == id;
            }

            var button = this.FindControl<Button>("AnalysisTab_" + tab);
            if (button is not null)
            {
                button.Classes.Set("active", tab == id);
            }
        }

        // 隐藏的 ItemsControl 可能在首次切入时才生成统计面板，这里重新应用一次列数
        ApplyPhoneLayout(Bounds.Width);
    }

    private double _keepOffsetY;

    private DateTime _userScrollAt = DateTime.MinValue;

    private bool _applyingOffset;

    /// <summary>
    /// 记住用户停留的滚动位置：截图 / 切窗口 / 内容重排后如果被莫名顶回顶部，就还原回去。
    /// 用户自己滚到顶部（1.2 秒内有滚轮 / 按键 / 拖动）时不做还原。
    /// </summary>
    private void HookScrollKeeper()
    {
        if (ContentScroll is null)
        {
            return;
        }

        ContentScroll.ScrollChanged += (_, _) =>
        {
            if (_applyingOffset)
            {
                return;
            }

            var extent = ContentScroll.Extent.Height;
            var viewport = ContentScroll.Viewport.Height;
            if (extent <= viewport + 2)
            {
                return;   // 内容还没成形，不记这个位置
            }

            var y = ContentScroll.Offset.Y;

            // 用户还没主动滚动过：任何「自己滚走」都当启动噪声，钉回顶部
            if (_userScrollAt == DateTime.MinValue)
            {
                if (y > 1)
                {
                    _applyingOffset = true;
                    ContentScroll.Offset = new Vector(0, 0);
                    _applyingOffset = false;
                    return;
                }

                _keepOffsetY = 0;
                return;
            }

            if (y > 1)
            {
                _keepOffsetY = y;
                return;
            }

            if (DateTime.Now - _userScrollAt < TimeSpan.FromSeconds(1.2))
            {
                _keepOffsetY = 0;
                return;
            }

            RestoreOffset();
        };

        ContentScroll.PointerWheelChanged += (_, _) => _userScrollAt = DateTime.Now;
        ContentScroll.PointerPressed += (_, _) => _userScrollAt = DateTime.Now;
        ContentScroll.KeyDown += (_, _) => _userScrollAt = DateTime.Now;
    }

    /// <summary>把滚动位置还回去（延后到布局完成，避免被再次钳到 0）。</summary>
    private void RestoreOffset()
    {
        if (ContentScroll is null || _keepOffsetY <= 1)
        {
            return;
        }

        var target = _keepOffsetY;
        Avalonia.Threading.Dispatcher.UIThread.Post(
            () =>
            {
                if (ContentScroll is null)
                {
                    return;
                }

                var max = Math.Max(0, ContentScroll.Extent.Height - ContentScroll.Viewport.Height);
                if (max < 1)
                {
                    return;
                }

                _applyingOffset = true;
                ContentScroll.Offset = new Vector(0, Math.Min(target, max));
                _applyingOffset = false;
            },
            Avalonia.Threading.DispatcherPriority.Loaded);
    }

    private void ApplyLayout(double width)
    {
        if (width <= 0)
        {
            return;
        }

        var compact = width < CompactWidth;
        if (_compact == compact)
        {
            return;
        }

        _compact = compact;

        if (compact)
        {
            Root.ColumnDefinitions = new ColumnDefinitions("*");
            Root.RowDefinitions = new RowDefinitions("Auto,*");

            Grid.SetColumn(RightHost, 0);
            Grid.SetRow(RightHost, 1);
            Grid.SetColumn(SidePanel, 0);
            Grid.SetRow(SidePanel, 0);

            SidePanel.MaxHeight = 560d;
            SidePanel.BorderThickness = new Thickness(0, 0, 0, 1);
        }
        else
        {
            Root.ColumnDefinitions = new ColumnDefinitions("352,*");
            Root.RowDefinitions = new RowDefinitions("*");

            Grid.SetColumn(RightHost, 1);
            Grid.SetRow(RightHost, 0);
            Grid.SetColumn(SidePanel, 0);
            Grid.SetRow(SidePanel, 0);

            SidePanel.MaxHeight = double.PositiveInfinity;
            SidePanel.BorderThickness = new Thickness(0, 0, 1, 0);
        }
    }

    /// <summary>点击吸顶便捷条上的持仓卡片，快速切换当前查看的标的。</summary>
    private void OnRowChipClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: HoldingRow row } && DataContext is PortfolioViewModel viewModel)
        {
            viewModel.LoadForEdit(row);
        }
    }

    /// <summary>点击行把该持仓载入左侧编辑区。</summary>
    private void OnRowClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: HoldingRow row } && DataContext is PortfolioViewModel viewModel)
        {
            viewModel.LoadForEdit(row);
        }
    }

    /// <summary>打开大屏监测。</summary>
    private void OnScreenClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PortfolioViewModel viewModel)
        {
            MonitorHost.ShowScreen(viewModel);
        }
    }

    /// <summary>打开置顶浮窗。</summary>
    private void OnFloatingClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is PortfolioViewModel viewModel)
        {
            MonitorHost.ShowFloating(viewModel);
        }
    }

    /// <summary>切换详情区间。</summary>
    private void OnRangeClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: RangeOption option } && DataContext is PortfolioViewModel viewModel)
        {
            viewModel.SetRangeCommand.Execute(option);
        }
    }

    /// <summary>勾选 / 取消某条均线。</summary>
    private void OnMaClick(object? sender, RoutedEventArgs e)
    {
        if (sender is ToggleButton { Tag: MaOption option } && DataContext is PortfolioViewModel viewModel)
        {
            viewModel.ToggleMaCommand.Execute(option);
        }
    }
    // ==================== 自定义布局：卡片排序与显隐 ====================

    private Dictionary<string, Control>? _leftCards;

    private Dictionary<string, Control>? _rightCards;
    private List<Control>? _leftOriginal;
    private List<Control>? _rightOriginal;

    private PortfolioViewModel? _layoutVm;

    /// <summary>上一次应用的布局签名：相同就不重建卡片，避免滚动位置被清空。</summary>
    private string _cardSignature = string.Empty;

    /// <summary>订阅视图模型的布局变更（重复调用安全）。</summary>
    private void HookCardLayout()
    {
        if (_layoutVm is not null)
        {
            _layoutVm.LayoutChanged -= ApplyCardLayout;
        }

        _layoutVm = DataContext as PortfolioViewModel;
        if (_layoutVm is not null)
        {
            _layoutVm.LayoutChanged += ApplyCardLayout;
        }

        ApplyCardLayout();
    }

    /// <summary>按布局设置重排卡片：隐藏的卡片从视觉树摘除，重新显示时挂回原位。</summary>
    private void ApplyCardLayout()
    {
        if (_layoutVm is null)
        {
            return;
        }

        // 布局没变化就不重建：重建会清空卡片，滚动条会被顶回顶部（截图 / 切窗口时尤其明显）
        var signature = string.Join("|", _layoutVm.LayoutWidgets.Select(w => $"{w.Group}:{w.Id}:{w.Order}:{w.IsVisible}"));
        if (signature == _cardSignature)
        {
            return;
        }

        _cardSignature = signature;
        _leftCards ??= BuildCardMap(LeftHost);
        _rightCards ??= BuildCardMap(WidgetHost);
        _leftOriginal ??= LeftHost.Children.ToList();
        _rightOriginal ??= WidgetHost.Children.ToList();
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
        }, Avalonia.Threading.DispatcherPriority.Background);

        var offset = ContentScroll?.Offset ?? default;

        ApplyCardGroup(_layoutVm, "左栏", LeftHost, _leftCards, _leftOriginal);
        ApplyCardGroup(_layoutVm, "右栏", WidgetHost, _rightCards, _rightOriginal);

        // 重建后把滚动位置还回去（等布局跑完再设，否则会被立刻钳到 0）
        if (offset.Y > 1 && ContentScroll is not null)
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(
                () =>
                {
                    if (ContentScroll is not null && Math.Abs(ContentScroll.Offset.Y - offset.Y) > 1)
                    {
                        ContentScroll.Offset = offset;
                    }
                },
                Avalonia.Threading.DispatcherPriority.Loaded);
        }
    }

    /// <summary>把宿主里的卡片按 Tag（即布局 widget id）建索引。</summary>
    private static Dictionary<string, Control> BuildCardMap(Panel host)
    {
        var map = new Dictionary<string, Control>(StringComparer.OrdinalIgnoreCase);
        foreach (var child in host.Children)
        {
            if (child is Control control && control.Tag is string id && id.Length > 0 && !map.ContainsKey(id))
            {
                map[id] = control;
            }
        }

        return map;
    }

    private static void ApplyCardGroup(
        PortfolioViewModel viewModel,
        string group,
        Panel host,
        Dictionary<string, Control> cards,
        List<Control> original)
    {
        var widgets = viewModel.LayoutWidgets.Where(w => w.Group == group).OrderBy(w => w.Order).ToList();
        if (widgets.Count == 0)
        {
            return;
        }

        // 按布局顺序排出要显示的卡片（隐藏的不占位）
        var ordered = new List<Control>();
        foreach (var widget in widgets)
        {
            if (!cards.TryGetValue(widget.Id, out var card))
            {
                continue;
            }

            card.IsVisible = widget.IsVisible;
            if (widget.IsVisible)
            {
                ordered.Add(card);
            }
        }

        // 关键：只替换「带 Tag 的槽位」，没有 Tag 的子元素（头部、KPI 区等）保持原位，
        // 否则每次重排都会把没打 Tag 的整块内容丢掉。
        var result = new List<Control>(original.Count);
        var next = 0;
        foreach (var child in original)
        {
            if (child.Tag is string id && cards.ContainsKey(id))
            {
                if (next < ordered.Count)
                {
                    result.Add(ordered[next]);
                    next++;
                }
            }
            else
            {
                result.Add(child);
            }
        }

        while (next < ordered.Count)
        {
            result.Add(ordered[next]);
            next++;
        }

        host.Children.Clear();
        foreach (var child in result)
        {
            host.Children.Add(child);
        }
    }

    /// <summary>复位 K 线的缩放与平移。</summary>
    private void OnChartViewChanged(object? sender, (int Start, int End) range)
    {
        if (VolumeHost is not null)
        {
            VolumeHost.CountHint = Math.Max(VolumeHost.CountHint, range.End);
            VolumeHost.ViewStart = range.Start;
            VolumeHost.ViewEnd = range.End;
        }
    }

    private void OnPrevBarClick(object? sender, RoutedEventArgs e) => DetailChartView?.StepRecent(-1);

    private void OnNextBarClick(object? sender, RoutedEventArgs e) => DetailChartView?.StepRecent(1);

    private void OnZoomInClick(object? sender, RoutedEventArgs e) => DetailChartView?.ZoomIn();

    private void OnZoomOutClick(object? sender, RoutedEventArgs e) => DetailChartView?.ZoomOut();

    private void HookChartView()
    {
        if (DetailChartView is not null)
        {
            DetailChartView.ViewChanged += OnChartViewChanged;
        }
    }

    private void OnResetChartViewClick(object? sender, RoutedEventArgs e) => DetailChartView.ResetView();
    /// <summary>
    /// 内层列表（文章 / 对话）滚到边界时把滚轮事件吃掉，
    /// 避免继续冒泡触发外层整页滚动，出现“联动滚动”。
    /// </summary>
    private void OnInnerScrollWheel(object? sender, PointerWheelEventArgs e)
    {
        if (sender is not ScrollViewer viewer)
        {
            return;
        }

        var atTop = viewer.Offset.Y <= 0.5;
        var atBottom = viewer.Offset.Y >= viewer.Extent.Height - viewer.Viewport.Height - 0.5;
        var up = e.Delta.Y > 0;

        // 已经滚到边界 → 不吃事件，交给外层页面继续滚（滚动链）
        if ((up && atTop) || (!up && atBottom))
        {
            return;
        }

        e.Handled = true;
    }
    /// <summary>
    /// 图表区域内的滚轮一律用于缩放，并吃掉事件，
    /// 避免滚到边界后把页面整体滚走（之前只有局部区域能缩放就是这个原因）。
    /// </summary>
    private void OnChartAreaWheel(object? sender, PointerWheelEventArgs e)
    {
        if (DetailChartView is null)
        {
            return;
        }

        if (e.Delta.Y > 0)
        {
            DetailChartView.ZoomIn();
        }
        else if (e.Delta.Y < 0)
        {
            DetailChartView.ZoomOut();
        }

        e.Handled = true;
    }
}
