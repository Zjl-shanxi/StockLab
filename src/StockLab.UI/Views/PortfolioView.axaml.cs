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

    public PortfolioView()
    {
        InitializeComponent();
        SizeChanged += (_, e) => ApplyLayout(e.NewSize.Width);
        Loaded += (_, _) =>
        {
            HookCardLayout();
            HookChartView();
        };
        DataContextChanged += (_, _) => HookCardLayout();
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

    private static readonly string[] LeftCardIds = { "edit", "deviation", "fields", "quote" };

    private static readonly string[] RightCardIds = { "header", "kpi", "table", "watch", "risk", "book", "limitup", "research", "sector", "detail" };

    private List<Control>? _leftCards;

    private List<Control>? _rightCards;

    private PortfolioViewModel? _layoutVm;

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

        _leftCards ??= LeftHost.Children.ToList();
        _rightCards ??= WidgetHost.Children.ToList();

        ApplyCardGroup(_layoutVm, "左栏", LeftHost, _leftCards, LeftCardIds);
        ApplyCardGroup(_layoutVm, "右栏", WidgetHost, _rightCards, RightCardIds);
    }

    private static void ApplyCardGroup(
        PortfolioViewModel viewModel,
        string group,
        Panel host,
        List<Control> cards,
        string[] ids)
    {
        var widgets = viewModel.LayoutWidgets.Where(w => w.Group == group).OrderBy(w => w.Order).ToList();
        if (widgets.Count == 0)
        {
            return;
        }

        host.Children.Clear();

        foreach (var widget in widgets)
        {
            var index = Array.IndexOf(ids, widget.Id);
            if (index < 0 || index >= cards.Count)
            {
                continue;
            }

            var card = cards[index];
            card.IsVisible = widget.IsVisible;
            host.Children.Add(card);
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
    /// <summary>选择持仓截图 → 交给 AI 识别。</summary>
    private async void OnImportImageClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not PortfolioViewModel viewModel || TopLevel.GetTopLevel(this) is not { } top)
        {
            return;
        }

        try
        {
            var files = await top.StorageProvider.OpenFilePickerAsync(new Avalonia.Platform.Storage.FilePickerOpenOptions
            {
                Title = "选择持仓截图",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new Avalonia.Platform.Storage.FilePickerFileType("图片")
                    {
                        Patterns = new[] { "*.png", "*.jpg", "*.jpeg", "*.webp", "*.bmp" },
                    },
                },
            });

            if (files.Count == 0)
            {
                return;
            }

            await using var stream = await files[0].OpenReadAsync();
            using var memory = new System.IO.MemoryStream();
            await stream.CopyToAsync(memory);

            var name = files[0].Name ?? string.Empty;
            var mime = name.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
                || name.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)
                ? "image/jpeg"
                : name.EndsWith(".webp", StringComparison.OrdinalIgnoreCase) ? "image/webp" : "image/png";

            await viewModel.ImportFromImageAsync(memory.ToArray(), mime);
        }
        catch (Exception ex)
        {
            Common.AppLog.Error("导入截图失败", ex);
        }
    }
}
