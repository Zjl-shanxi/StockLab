// ********************************************
//  ClassName：       ChartModel.cs
//  CreateTime：      2026-11-30  17:06
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  17:10
//  UpdateAuthor：    DeepSeek
// ********************************************

using Avalonia.Media;

namespace StockLab.UI.Controls;

/// <summary>图表横轴的一个数据点（索引 + 日期 + 显示文本）。</summary>
public readonly record struct ChartPoint(DateTime Date, string Label);

/// <summary>折线序列。值数组允许 null，表示该点无数据（断线）。</summary>
public sealed class ChartSeries
{
    public string Name { get; init; } = string.Empty;

    public double?[] Values { get; init; } = Array.Empty<double?>();

    public Color Color { get; init; } = Color.Parse("#4C8DFF");

    public double Thickness { get; init; } = 1.7;

    /// <summary>是否绘制面积渐变填充。</summary>
    public bool Fill { get; init; }

    public bool Dashed { get; init; }
}

/// <summary>纵向色带，用于标记买入区 / 卖出区。</summary>
public sealed class ChartBand
{
    public double From { get; init; }

    public double To { get; init; }

    public Color Color { get; init; }
}

/// <summary>水平参考线（阈值线、零轴等）。</summary>
public sealed class ChartRule
{
    public double Value { get; init; }

    public Color Color { get; init; } = Color.Parse("#64708A");

    public string? Label { get; init; }

    public bool Dashed { get; init; } = true;
}

/// <summary>买卖点标记。</summary>
public sealed class ChartMarker
{
    public int Index { get; init; }

    public double Value { get; init; }

    public bool IsBuy { get; init; }

    public Color Color { get; init; }
}

/// <summary>K 线数据集合。</summary>
public sealed class CandleSet
{
    public double[] Open { get; init; } = Array.Empty<double>();

    public double[] High { get; init; } = Array.Empty<double>();

    public double[] Low { get; init; } = Array.Empty<double>();

    public double[] Close { get; init; } = Array.Empty<double>();
}

/// <summary>
/// 图表模型：由视图模型构建后交给 <see cref="ChartView"/> 渲染。
/// 保持纯数据，方便主题切换或导出时重建。
/// </summary>
public sealed class ChartModel
{
    public IReadOnlyList<ChartPoint> Points { get; init; } = Array.Empty<ChartPoint>();

    public List<ChartSeries> Series { get; } = new();

    public List<ChartBand> Bands { get; } = new();

    public List<ChartRule> Rules { get; } = new();

    public List<ChartMarker> Markers { get; } = new();

    public CandleSet? Candles { get; init; }

    /// <summary>数值格式，例如 0.00 / 0.000 / #,##0。</summary>
    public string ValueFormat { get; init; } = "0.00";

    /// <summary>是否按百分比显示纵轴与提示。</summary>
    public bool IsPercent { get; init; }

    /// <summary>数值后缀，例如 "元"。</summary>
    public string? Unit { get; init; }

    public string EmptyText { get; init; } = "运行回测后显示图表";

    public bool IsEmpty => Points.Count == 0;
}
