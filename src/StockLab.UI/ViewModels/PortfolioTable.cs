// ********************************************
//  ClassName：       PortfolioTable.cs
//  CreateTime：      2026-11-30  22:02
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-01  14:32
//  UpdateAuthor：    DeepSeek
// ********************************************

using System.Collections.ObjectModel;
using Avalonia.Media;
using StockLab.UI.Common;

namespace StockLab.UI.ViewModels;

/// <summary>持仓表的一列定义（表头 + 字段开关共用）。</summary>
public sealed class PortfolioColumn : ViewModelBase
{
    private bool _isVisible = true;

    public string Key { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    /// <summary>列宽（像素），表头与数据行共用保证对齐。</summary>
    public double Width { get; init; } = 80d;

    public TextAlignment Alignment { get; init; } = TextAlignment.Left;

    /// <summary>字段分组：基础 / 收益 / 周期 / 量能 / 偏离率 / 其他。</summary>
    public string Group { get; init; } = "基础";

    /// <summary>口径说明，表头悬浮提示用。</summary>
    public string Hint { get; init; } = string.Empty;

    public bool IsVisible
    {
        get => _isVisible;
        set => SetProperty(ref _isVisible, value);
    }
}

/// <summary>字段分组，用于「显示字段」区域按类展示。</summary>
public sealed class ColumnGroup
{
    public string Title { get; init; } = string.Empty;

    public IReadOnlyList<PortfolioColumn> Columns { get; init; } = Array.Empty<PortfolioColumn>();
}

/// <summary>
/// 持仓表中的一个单元格。可变更：盘中刷新时只改文本与颜色，不重建控件。
/// </summary>
public sealed class PortfolioCell : ViewModelBase
{
    private string _text = string.Empty;

    private IBrush _brush = Palette.Text;

    public double Width { get; init; } = 80d;

    public TextAlignment Alignment { get; init; } = TextAlignment.Left;

    public string Text
    {
        get => _text;
        set => SetProperty(ref _text, value);
    }

    public IBrush Brush
    {
        get => _brush;
        set => SetProperty(ref _brush, value);
    }
}

/// <summary>
/// 持仓表的一行（点击可载入编辑器，浮窗 / 吸顶快捷条也用同一份数据）。
/// 行对象会在多次刷新之间复用，只更新属性值，避免每秒重建控件造成卡顿。
/// </summary>
public sealed class HoldingRow : ViewModelBase
{
    private string _name = string.Empty;

    private string _priceText = string.Empty;

    private string _changeText = string.Empty;

    private IBrush _changeBrush = Palette.Secondary;

    private string _profitText = string.Empty;

    private IBrush _profitBrush = Palette.Secondary;

    private string _deviationText = string.Empty;

    private IBrush _deviationBrush = Palette.Secondary;

    private bool _isLive;

    private bool _isSelected;

    private IBrush _rowBrush = Brushes.Transparent;

    public string Symbol { get; init; } = string.Empty;

    public double Cost { get; set; }

    public double Shares { get; set; }

    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value);
    }

    /// <summary>现价文本（浮窗用）。</summary>
    public string PriceText
    {
        get => _priceText;
        set => SetProperty(ref _priceText, value);
    }

    /// <summary>涨跌幅文本（浮窗用）。</summary>
    public string ChangeText
    {
        get => _changeText;
        set => SetProperty(ref _changeText, value);
    }

    /// <summary>涨跌幅颜色（浮窗用）。</summary>
    public IBrush ChangeBrush
    {
        get => _changeBrush;
        set => SetProperty(ref _changeBrush, value);
    }

    /// <summary>盈亏文本（浮窗用）。</summary>
    public string ProfitText
    {
        get => _profitText;
        set => SetProperty(ref _profitText, value);
    }

    /// <summary>盈亏颜色（浮窗用）。</summary>
    public IBrush ProfitBrush
    {
        get => _profitBrush;
        set => SetProperty(ref _profitBrush, value);
    }

    /// <summary>偏离率文本（浮窗用）。</summary>
    public string DeviationText
    {
        get => _deviationText;
        set => SetProperty(ref _deviationText, value);
    }

    /// <summary>偏离率颜色（浮窗用）。</summary>
    public IBrush DeviationBrush
    {
        get => _deviationBrush;
        set => SetProperty(ref _deviationBrush, value);
    }

    /// <summary>是否使用盘中实时价。</summary>
    public bool IsLive
    {
        get => _isLive;
        set => SetProperty(ref _isLive, value);
    }

    public ObservableCollection<PortfolioCell> Cells { get; } = new();

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    /// <summary>行背景：选中时为浅色高亮。</summary>
    public IBrush RowBrush
    {
        get => _rowBrush;
        set => SetProperty(ref _rowBrush, value);
    }
}

/// <summary>详情图上的均线开关（可同时勾选多条，5 / 10 / 20 / 60 …）。</summary>
public sealed class MaOption : ViewModelBase
{
    private bool _isOn;

    public int Period { get; init; }

    public string Label => $"MA{Period}";

    public bool IsOn
    {
        get => _isOn;
        set => SetProperty(ref _isOn, value);
    }
}

/// <summary>详情图的区间选择（近 1 月 / 3 月 / 6 月 / 1 年 / 全部）。</summary>
public sealed class RangeOption : ViewModelBase
{
    private bool _isActive;

    public string Label { get; init; } = string.Empty;

    /// <summary>交易日数量；0 表示全部。</summary>
    public int Days { get; init; }

    public bool IsActive
    {
        get => _isActive;
        set => SetProperty(ref _isActive, value);
    }
}
