// ********************************************
//  ClassName：       DisplayItems.cs
//  CreateTime：      2026-11-30  17:43
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  17:44
//  UpdateAuthor：    DeepSeek
// ********************************************

using Avalonia.Media;
using StockLab.UI.Common;
using StockLab.Core.Data;

namespace StockLab.UI.ViewModels;

/// <summary>KPI 指标卡。</summary>
public sealed class StatItem : ViewModelBase
{
    private string _label = string.Empty;

    private string _value = "—";

    private string _sub = string.Empty;

    private IBrush _valueBrush = Palette.Text;   // 跟随主题，避免浅色下白字看不见

    private IBrush _accentBrush = Brushes.Gray;

    /// <summary>标题：盘中刷新时就地更新。</summary>
    public string Label
    {
        get => _label;
        set => SetProperty(ref _label, value);
    }

    /// <summary>主数值：盘中刷新时就地更新，不重建控件。</summary>
    public string Value
    {
        get => _value;
        set => SetProperty(ref _value, value);
    }

    public string Sub
    {
        get => _sub;
        set => SetProperty(ref _sub, value);
    }

    public IBrush ValueBrush
    {
        get => _valueBrush;
        set => SetProperty(ref _valueBrush, value);
    }

    public IBrush AccentBrush
    {
        get => _accentBrush;
        set => SetProperty(ref _accentBrush, value);
    }
}

/// <summary>指标表中的一行。</summary>
public sealed class MetricItem
{
    public string Label { get; init; } = string.Empty;

    public string Value { get; init; } = "—";

    public IBrush? ValueBrush { get; init; }
}

/// <summary>指标表分组。</summary>
public sealed class MetricGroup
{
    public string Title { get; init; } = string.Empty;

    public IReadOnlyList<MetricItem> Items { get; init; } = Array.Empty<MetricItem>();
}

/// <summary>成交明细行。</summary>
public sealed class TradeRow
{
    public string No { get; init; } = string.Empty;

    public string EntryDate { get; init; } = string.Empty;

    public string EntryPrice { get; init; } = string.Empty;

    public string ExitDate { get; init; } = "—";

    public string ExitPrice { get; init; } = "—";

    public string Shares { get; init; } = string.Empty;

    public string Profit { get; init; } = "—";

    public string Return { get; init; } = "—";

    public string HoldingDays { get; init; } = "—";

    public string Status { get; init; } = string.Empty;

    public IBrush ProfitBrush { get; init; } = Brushes.White;

    public IBrush StatusBrush { get; init; } = Brushes.Gray;
}

/// <summary>图表图例项。</summary>
public sealed class LegendItem
{
    public string Name { get; init; } = string.Empty;

    public IBrush Brush { get; init; } = Brushes.Gray;
}

/// <summary>仓位模式。</summary>
public sealed class PositionOption
{
    public PositionOption(string label, double ratio)
    {
        Label = label;
        Ratio = ratio;
    }

    public string Label { get; }

    public double Ratio { get; }

    public override string ToString() => Label;
}

/// <summary>数据源选项：对应某个数据平台，或「自动」优先级链。</summary>
public sealed class SourceOption
{
    public SourceOption(string label, DataSourceMode mode, string? providerId, string note)
    {
        Label = label;
        Mode = mode;
        ProviderId = providerId;
        Note = note;
    }

    public string Label { get; }

    public DataSourceMode Mode { get; }

    /// <summary>平台标识，null 表示自动。</summary>
    public string? ProviderId { get; }

    /// <summary>平台接入说明。</summary>
    public string Note { get; }

    public override string ToString() => Label;
}
