// ********************************************
//  ClassName：       PerformanceCalculator.cs
//  CreateTime：      2026-11-30  16:02
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  16:02
//  UpdateAuthor：    DeepSeek
// ********************************************

using StockLab.Core.Models;

namespace StockLab.Core.Backtest;

/// <summary>
/// 绩效指标计算：收益率、年化、波动率、夏普、最大回撤与交易统计。
/// 所有比率字段均返回小数（0.12 表示 12%）。
/// </summary>
public static class PerformanceCalculator
{
    /// <summary>无风险利率，用于夏普比率，取 2%。</summary>
    public const double RiskFreeRate = 0.02d;

    /// <summary>一年交易日数，用于波动率年化。</summary>
    public const int TradingDaysPerYear = 252;

    /// <summary>
    /// 根据净值曲线与成交记录计算全部绩效指标。
    /// </summary>
    public static PerformanceMetrics Calculate(
        BacktestRequest request,
        IReadOnlyList<EquityPoint> equity,
        IReadOnlyList<DeviationPoint> deviations,
        IReadOnlyList<TradeRecord> trades)
    {
        var metrics = new PerformanceMetrics();
        if (equity.Count == 0)
        {
            return metrics;
        }

        var first = equity[0];
        var last = equity[^1];

        metrics.StrategyReturn = last.StrategyNav - 1d;
        metrics.BenchmarkReturn = last.BenchmarkNav - 1d;
        metrics.StockReturn = last.StockNav - 1d;
        metrics.ExcessReturn = metrics.StrategyReturn - metrics.BenchmarkReturn;
        metrics.FinalEquity = last.Equity;
        metrics.FinalNav = last.StrategyNav;
        metrics.TradingDays = equity.Count;
        metrics.CalendarDays = Math.Max(1, (last.Date - first.Date).Days);

        var years = metrics.CalendarDays / 365d;
        if (years > 0 && metrics.StrategyReturn > -1d)
        {
            metrics.AnnualizedReturn = Math.Pow(1d + metrics.StrategyReturn, 1d / years) - 1d;
        }

        // ---- 日收益率序列 → 年化波动率 → 夏普 ----
        var returns = new List<double>(equity.Count);
        for (var i = 1; i < equity.Count; i++)
        {
            var prev = equity[i - 1].Equity;
            if (prev > 1e-9)
            {
                returns.Add(equity[i].Equity / prev - 1d);
            }
        }

        if (returns.Count > 1)
        {
            var mean = returns.Average();
            var variance = returns.Sum(r => (r - mean) * (r - mean)) / (returns.Count - 1);
            metrics.AnnualVolatility = Math.Sqrt(variance) * Math.Sqrt(TradingDaysPerYear);
        }

        if (metrics.AnnualVolatility > 1e-9)
        {
            metrics.Sharpe = (metrics.AnnualizedReturn - RiskFreeRate) / metrics.AnnualVolatility;
        }

        // ---- 最大回撤 ----
        var peak = double.MinValue;
        var peakDate = first.Date;
        var maxDrawdown = 0d;
        var bestPeakDate = first.Date;
        var troughDate = first.Date;

        foreach (var point in equity)
        {
            if (point.Equity > peak)
            {
                peak = point.Equity;
                peakDate = point.Date;
            }

            if (peak <= 1e-9)
            {
                continue;
            }

            var drawdown = point.Equity / peak - 1d;
            if (drawdown < maxDrawdown)
            {
                maxDrawdown = drawdown;
                bestPeakDate = peakDate;
                troughDate = point.Date;
            }
        }

        metrics.MaxDrawdown = maxDrawdown;
        metrics.MaxDrawdownPeakDate = bestPeakDate;
        metrics.MaxDrawdownTroughDate = troughDate;

        // ---- 交易统计 ----
        var closed = trades.Where(t => !t.IsOpen).ToList();
        var wins = closed.Where(t => t.Profit > 0).ToList();
        var losses = closed.Where(t => t.Profit <= 0).ToList();

        metrics.TradeCount = closed.Count;
        metrics.OpenTradeCount = trades.Count(t => t.IsOpen);
        metrics.WinCount = wins.Count;
        metrics.LossCount = losses.Count;
        metrics.WinRate = closed.Count > 0 ? (double)wins.Count / closed.Count : 0d;
        metrics.AvgWin = wins.Count > 0 ? wins.Average(t => t.Profit) : 0d;
        metrics.AvgLoss = losses.Count > 0 ? losses.Average(t => t.Profit) : 0d;

        var avgLossAbs = Math.Abs(metrics.AvgLoss);
        if (avgLossAbs > 1e-9)
        {
            metrics.ProfitFactor = metrics.AvgWin / avgLossAbs;
        }
        else if (metrics.AvgWin > 0)
        {
            metrics.ProfitFactor = double.PositiveInfinity;
        }

        metrics.AvgHoldingDays = closed.Count > 0 ? closed.Average(t => t.HoldingDays) : 0d;
        metrics.MaxWin = wins.Count > 0 ? wins.Max(t => t.Profit) : 0d;
        metrics.MaxLoss = losses.Count > 0 ? losses.Min(t => t.Profit) : 0d;
        metrics.TotalCommission = trades.Sum(t => t.Fee);

        if (deviations.Count > 0)
        {
            metrics.Exposure = (double)deviations.Count(d => d.InPosition) / deviations.Count;
        }

        return metrics;
    }
}
