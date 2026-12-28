// ********************************************
//  ClassName：       PortfolioModels.cs
//  CreateTime：      2026-11-30  21:34
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  21:44
//  UpdateAuthor：    DeepSeek
// ********************************************

namespace StockLab.Core.Models;

/// <summary>一笔持仓的输入：代码、成本价、数量。</summary>
public class HoldingInput
{
    public string Symbol { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>每股成本（含费用摊薄后的成本价）。</summary>
    public double Cost { get; set; }

    /// <summary>持有数量（股 / 份）。</summary>
    public double Shares { get; set; }

    /// <summary>今日买入的股数（这部分只按买入价算今日盈亏）。</summary>
    public double TodayBuyShares { get; set; }

    /// <summary>今日买入的成交均价。</summary>
    public double TodayBuyPrice { get; set; }
}

/// <summary>持仓看板的可配置参数。</summary>
public class PortfolioOptions
{
    /// <summary>偏离率使用的均线周期。</summary>
    public int MaPeriod { get; set; } = 20;

    /// <summary>买入阈值（偏离率 ≤ 该值视为买入区），负数。</summary>
    public double BuyDeviation { get; set; } = -5d;

    /// <summary>卖出阈值（偏离率 ≥ 该值视为卖出区），正数。</summary>
    public double SellDeviation { get; set; } = 5d;

    /// <summary>周期分析使用的交易日长度。</summary>
    public int[] Periods { get; set; } = { 5, 10, 20, 60 };

    public void Normalize()
    {
        MaPeriod = Math.Clamp(MaPeriod, 2, 250);
        if (BuyDeviation > 0) BuyDeviation = -BuyDeviation;
        if (SellDeviation < 0) SellDeviation = Math.Abs(SellDeviation);
        BuyDeviation = Math.Clamp(BuyDeviation, -50d, -0.1d);
        SellDeviation = Math.Clamp(SellDeviation, 0.1d, 50d);

        if (Periods is null || Periods.Length == 0)
        {
            Periods = new[] { 5, 10, 20, 60 };
        }

        Periods = Periods.Where(p => p > 1 && p <= 250).Distinct().OrderBy(p => p).ToArray();
        if (Periods.Length == 0)
        {
            Periods = new[] { 5, 10, 20, 60 };
        }
    }
}

/// <summary>单只持仓的行情与收益计算结果。</summary>
public class HoldingMetrics
{
    public string Symbol { get; set; } = string.Empty;

    public string ShortCode => Symbol.Length > 2 ? Symbol[2..].ToUpperInvariant() : Symbol.ToUpperInvariant();

    public string Name { get; set; } = string.Empty;

    public double Cost { get; set; }

    public double Shares { get; set; }

    /// <summary>最新收盘价（作为现价）。</summary>
    public double Price { get; set; }

    public double PrevClose { get; set; }

    /// <summary>行情日期。</summary>
    public DateTime TradeDate { get; set; }

    public double MarketValue => Price * Shares;

    public double CostValue => Cost * Shares;

    public double Profit => MarketValue - CostValue;

    public double ProfitRate => CostValue > 1e-9 ? Profit / CostValue : 0d;

    /// <summary>当日涨跌幅。</summary>
    public double DayChange => PrevClose > 1e-9 ? Price / PrevClose - 1d : 0d;

    /// <summary>当日盈亏金额。</summary>
    public double DayProfit { get; set; }

    /// <summary>本月涨跌幅（以上月最后一个交易日收盘价为基准）。</summary>
    public double MonthChange { get; set; }

    /// <summary>本月盈亏金额（以上月最后一个交易日收盘价为基准）。</summary>
    public double MonthProfit { get; set; }

    /// <summary>月基准价：上月最后一个交易日的收盘价。</summary>
    public double MonthBasePrice { get; set; }

    /// <summary>月基准日期：上月最后一个交易日。</summary>
    public DateTime MonthBaseDate { get; set; }

    /// <summary>本月之前的累计浮动盈亏 = 总盈亏 − 本月盈亏。</summary>
    public double ProfitBeforeMonth => Profit - MonthProfit;

    /// <summary>是否使用了盘中实时价（否则为收盘价口径）。</summary>
    public bool IsLive { get; set; }

    /// <summary>行情时间：实时模式下为报价时间，否则为最后一根日线日期。</summary>
    public DateTime QuoteTime { get; set; }

    /// <summary>周期涨跌幅，与 <see cref="PortfolioOptions.Periods"/> 一一对应。</summary>
    public double?[] PeriodReturns { get; set; } = Array.Empty<double?>();

    public double MaValue { get; set; }

    /// <summary>偏离率（百分点，例如 -3.2 表示低于均线 3.2%）。</summary>
    public double Deviation { get; set; }

    /// <summary>信号文案：买入区 / 卖出区 / 持有区。</summary>
    public string Signal { get; set; } = "—";

    public double Volume { get; set; }

    /// <summary>5 日均量（不含当日）。</summary>
    public double AvgVolume5 { get; set; }

    /// <summary>量比 = 当日成交量 / 5 日均量。</summary>
    public double VolumeRatio { get; set; }

    /// <summary>市值占比。</summary>
    public double Weight { get; set; }

    /// <summary>取数或计算失败原因。</summary>
    public string? Error { get; set; }

    public bool HasError => !string.IsNullOrEmpty(Error);

    public static HoldingMetrics Failed(HoldingInput input, string message) => new()
    {
        Symbol = input.Symbol,
        Name = string.IsNullOrWhiteSpace(input.Name) ? input.Symbol : input.Name,
        Cost = input.Cost,
        Shares = input.Shares,
        Error = message,
        Signal = "—",
    };
}

/// <summary>组合汇总。</summary>
public class PortfolioTotals
{
    public double MarketValue { get; set; }

    public double CostValue { get; set; }

    public double Profit => MarketValue - CostValue;

    public double ProfitRate => CostValue > 1e-9 ? Profit / CostValue : 0d;

    public double DayProfit { get; set; }

    public double DayChangeRate => MarketValue - DayProfit > 1e-9 ? DayProfit / (MarketValue - DayProfit) : 0d;

    public double MonthProfit { get; set; }

    public double MonthChangeRate => MarketValue - MonthProfit > 1e-9 ? MonthProfit / (MarketValue - MonthProfit) : 0d;

    public int Count { get; set; }

    public int UpCount { get; set; }

    public int DownCount { get; set; }

    public int ErrorCount { get; set; }

    public DateTime AsOf { get; set; }
}

/// <summary>一次持仓看板计算的完整结果。</summary>
public class PortfolioSnapshot
{
    public IReadOnlyList<HoldingMetrics> Holdings { get; init; } = Array.Empty<HoldingMetrics>();

    public PortfolioTotals Totals { get; init; } = new();

    public PortfolioOptions Options { get; init; } = new();

    public IReadOnlyList<string> Messages { get; init; } = Array.Empty<string>();

    public string SourceName { get; init; } = string.Empty;

    public bool IsDemo { get; init; }

    /// <summary>按汇总结果回填各标的权重并生成快照。</summary>
    public static PortfolioSnapshot Create(
        IReadOnlyList<HoldingMetrics> holdings,
        PortfolioOptions options,
        string sourceName = "",
        bool isDemo = false,
        IReadOnlyList<string>? messages = null)
    {
        var ok = holdings.Where(h => !h.HasError).ToList();
        var totals = new PortfolioTotals
        {
            MarketValue = ok.Sum(h => h.MarketValue),
            CostValue = ok.Sum(h => h.CostValue),
            DayProfit = ok.Sum(h => h.DayProfit),
            MonthProfit = ok.Sum(h => h.MonthProfit),
            Count = holdings.Count,
            UpCount = ok.Count(h => h.DayChange > 0),
            DownCount = ok.Count(h => h.DayChange < 0),
            ErrorCount = holdings.Count - ok.Count,
            AsOf = ok.Count > 0 ? ok.Max(h => h.TradeDate) : DateTime.Today,
        };

        foreach (var holding in ok)
        {
            holding.Weight = totals.MarketValue > 1e-9 ? holding.MarketValue / totals.MarketValue : 0d;
        }

        return new PortfolioSnapshot
        {
            Holdings = holdings,
            Totals = totals,
            Options = options,
            SourceName = sourceName,
            IsDemo = isDemo,
            Messages = messages ?? Array.Empty<string>(),
        };
    }
}
