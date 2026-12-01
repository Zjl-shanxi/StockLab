// ********************************************
//  ClassName：       BacktestResult.cs
//  CreateTime：      2026-11-30  15:52
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  15:56
//  UpdateAuthor：    DeepSeek
// ********************************************

namespace StockLab.Core.Models;

/// <summary>某一个交易日的偏离率采样点。</summary>
public readonly record struct DeviationPoint(DateTime Date, double Close, double Ma, double Deviation, bool InPosition);

/// <summary>某一个交易日的净值采样点，三者均以 1.0 为起点。</summary>
public readonly record struct EquityPoint(DateTime Date, double Equity, double StrategyNav, double BenchmarkNav, double StockNav);

/// <summary>一笔完整（或尚未平仓）的交易。</summary>
public class TradeRecord
{
    public int No { get; set; }

    public DateTime EntryDate { get; set; }

    public double EntryPrice { get; set; }

    public double EntryDeviation { get; set; }

    public DateTime? ExitDate { get; set; }

    public double? ExitPrice { get; set; }

    public double? ExitDeviation { get; set; }

    public long Shares { get; set; }

    public double EntryAmount { get; set; }

    public double ExitAmount { get; set; }

    /// <summary>买卖双边费用合计。</summary>
    public double Fee { get; set; }

    /// <summary>扣费后的净盈亏。</summary>
    public double Profit { get; set; }

    /// <summary>相对建仓成本的收益率（小数，0.05 = 5%）。</summary>
    public double ReturnRate { get; set; }

    /// <summary>持有交易日数。</summary>
    public int HoldingDays { get; set; }

    /// <summary>是否仍在持仓中。</summary>
    public bool IsOpen { get; set; }

    /// <summary>状态文案：已平仓 / 持仓中。</summary>
    public string Status => IsOpen ? "持仓中" : "已平仓";
}

/// <summary>区间偏离率统计。</summary>
public class DeviationStats
{
    /// <summary>最新一个交易日的偏离率。</summary>
    public double Current { get; set; }

    public DateTime CurrentDate { get; set; }

    public double Max { get; set; }

    public DateTime MaxDate { get; set; }

    public double Min { get; set; }

    public DateTime MinDate { get; set; }

    public double Mean { get; set; }

    public double Std { get; set; }

    /// <summary>触发买入信号的次数（不含已持仓时的重复信号）。</summary>
    public int BuySignals { get; set; }

    /// <summary>触发卖出信号的次数。</summary>
    public int SellSignals { get; set; }

    /// <summary>区间内均线之上的交易日占比（小数）。</summary>
    public double AboveMaRatio { get; set; }
}

/// <summary>绩效指标集合。比率类字段均为小数（0.12 = 12%）。</summary>
public class PerformanceMetrics
{
    public double StrategyReturn { get; set; }

    public double BenchmarkReturn { get; set; }

    public double StockReturn { get; set; }

    /// <summary>策略收益 - 基准（指数）收益。</summary>
    public double ExcessReturn { get; set; }

    public double AnnualizedReturn { get; set; }

    public double MaxDrawdown { get; set; }

    public DateTime MaxDrawdownPeakDate { get; set; }

    public DateTime MaxDrawdownTroughDate { get; set; }

    public double AnnualVolatility { get; set; }

    public double Sharpe { get; set; }

    public int TradeCount { get; set; }

    public int OpenTradeCount { get; set; }

    public int WinCount { get; set; }

    public int LossCount { get; set; }

    public double WinRate { get; set; }

    /// <summary>盈亏比 = 平均盈利 / 平均亏损绝对值。</summary>
    public double ProfitFactor { get; set; }

    public double AvgWin { get; set; }

    public double AvgLoss { get; set; }

    public double AvgHoldingDays { get; set; }

    public double MaxWin { get; set; }

    public double MaxLoss { get; set; }

    /// <summary>持仓交易日占比。</summary>
    public double Exposure { get; set; }

    public double TotalCommission { get; set; }

    public double FinalEquity { get; set; }

    /// <summary>期末净值（初始为 1）。</summary>
    public double FinalNav { get; set; }

    public int TradingDays { get; set; }

    public int CalendarDays { get; set; }
}

/// <summary>回测结果聚合对象。</summary>
public class BacktestResult
{
    public BacktestRequest Request { get; set; } = new();

    public BarSeries Stock { get; set; } = BarSeries.Empty;

    public BarSeries? Benchmark { get; set; }

    public IReadOnlyList<DeviationPoint> Deviations { get; set; } = Array.Empty<DeviationPoint>();

    public IReadOnlyList<EquityPoint> Equity { get; set; } = Array.Empty<EquityPoint>();

    public IReadOnlyList<TradeRecord> Trades { get; set; } = Array.Empty<TradeRecord>();

    public PerformanceMetrics Metrics { get; set; } = new();

    public DeviationStats DeviationStats { get; set; } = new();

    public IReadOnlyList<string> Warnings { get; set; } = Array.Empty<string>();

    /// <summary>致命错误信息，非空表示本次回测失败。</summary>
    public string? Error { get; set; }

    public bool HasError => !string.IsNullOrEmpty(Error);

    public bool HasResult => !HasError && Deviations.Count > 0;

    public DateTime FirstDate => Deviations.Count > 0 ? Deviations[0].Date : default;

    public DateTime LastDate => Deviations.Count > 0 ? Deviations[^1].Date : default;

    /// <summary>构造一个失败结果。</summary>
    public static BacktestResult Failed(BacktestRequest request, string message) => new()
    {
        Request = request,
        Error = message,
    };
}
