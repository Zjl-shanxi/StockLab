using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using StockLab.UI.ViewModels;

namespace StockLab.UI.Views;

/// <summary>板块强度分析页：桌面左右两栏，窄屏上下单列。</summary>
public partial class SectorAnalysisView : UserControl
{
    private bool _singleColumn;

    public SectorAnalysisView()
    {
        InitializeComponent();
        SizeChanged += (_, e) => ApplyLayout(e.NewSize.Width);
    }

    private void ApplyLayout(double width)
    {
        if (width <= 0d) return;
        var single = width < 980d;
        if (single == _singleColumn) return;
        _singleColumn = single;
        if (single)
        {
            SectorSplit.ColumnDefinitions = new ColumnDefinitions("*");
            SectorSplit.RowDefinitions = new RowDefinitions("Auto,Auto");
            Grid.SetColumn(DetailPanel, 0);
            Grid.SetRow(DetailPanel, 0);
            Grid.SetColumn(SectorListPanel, 0);
            Grid.SetRow(SectorListPanel, 1);
            DetailPanel.Margin = new Thickness(0, 0, 0, 12);
        }
        else
        {
            SectorSplit.ColumnDefinitions = new ColumnDefinitions("*,18,430");
            SectorSplit.RowDefinitions = new RowDefinitions("Auto,Auto");
            Grid.SetColumn(SectorListPanel, 0);
            Grid.SetRow(SectorListPanel, 0);
            Grid.SetColumn(DetailPanel, 2);
            Grid.SetRow(DetailPanel, 0);
            DetailPanel.Margin = new Thickness(0);
        }
    }

    private async void OnBoardClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: SectorBoardRowVm row } && DataContext is SectorAnalysisViewModel vm)
        {
            await vm.SelectBoardAsync(row);
            if (_singleColumn) DetailPanel.BringIntoView();
        }
    }
}
