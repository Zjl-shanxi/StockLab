// ********************************************
//  ClassName：       MoneyFlowModels.cs
//  CreateTime：      2026-11-30  23:20
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-01  03:46
//  UpdateAuthor：    DeepSeek
// ********************************************

namespace StockLab.Core.Models;

/// <summary>一个交易日的资金流向（单位：元）。</summary>
public sealed class MoneyFlowPoint
{
    public DateTime Date { get; init; }

    /// <summary>主力净流入（大单 + 超大单）。</summary>
    public double MainNet { get; init; }

    /// <summary>大单净流入。</summary>
    public double LargeNet { get; init; }

    /// <summary>超大单净流入。</summary>
    public double SuperNet { get; init; }

    /// <summary>小单净流入。</summary>
    public double SmallNet { get; init; }

    /// <summary>中单净流入。</summary>
    public double MediumNet { get; init; }

    /// <summary>主力净占比（%）。</summary>
    public double MainPct { get; init; }

    /// <summary>当日收盘价。</summary>
    public double Close { get; init; }

    /// <summary>当日涨跌幅（%）。</summary>
    public double ChangeRate { get; init; }

    /// <summary>主力是否净流入。</summary>
    public bool IsInflow => MainNet >= 0d;
}

/// <summary>一段区间的资金流向序列。</summary>
public sealed class MoneyFlowSeries
{
    public string Symbol { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string SourceName { get; init; } = "东方财富";

    public IReadOnlyList<MoneyFlowPoint> Points { get; init; } = Array.Empty<MoneyFlowPoint>();

    public bool HasData => Points.Count > 0;

    /// <summary>最近 N 个交易日的主力净流入合计。</summary>
    public double SumMain(int days)
    {
        if (Points.Count == 0 || days <= 0)
        {
            return 0d;
        }

        var take = Math.Min(days, Points.Count);
        var sum = 0d;
        for (var i = Points.Count - take; i < Points.Count; i++)
        {
            sum += Points[i].MainNet;
        }

        return sum;
    }

    /// <summary>最近一个交易日的资金流向。</summary>
    public MoneyFlowPoint? Latest => Points.Count > 0 ? Points[^1] : null;
}
