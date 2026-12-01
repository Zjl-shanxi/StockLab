// ********************************************
//  ClassName：       PortfolioView.axaml.cs
//  CreateTime：      2026-11-30  22:34
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  22:38
//  UpdateAuthor：    DeepSeek
// ********************************************

using Avalonia;
using Avalonia.Controls;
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
}
