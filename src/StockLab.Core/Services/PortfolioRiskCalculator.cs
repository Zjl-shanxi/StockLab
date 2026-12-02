// ********************************************
//  ClassName：       PortfolioRiskCalculator.cs
//  CreateTime：      2026-12-02  10:58
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-02  11:02
//  UpdateAuthor：    DeepSeek
//  ********************************************

using StockLab.Core.Models;

namespace StockLab.Core.Services;

/// <summary>
/// 用「当前持仓份额 + 历史收盘价」反推组合的风险特征，**不需要成交台账**。
/// <para>
/// 语义：假设过去 N 个交易日一直持有现在的这些份额，这个组合的收益与风险是多少。
/// 对「持仓统计」足够用；等以后接入成交台账，再换成真实资金曲线即可。
/// </para>
/// </summary>
public sealed record RiskMetrics(
    int SampleDays,
    DateTime From,
    DateTime To,
    double PeriodReturn,
    double AnnualReturn,
    double AnnualVolatility,
    double MaxDrawdown,
    double Sharpe,
    double Beta,
    double Correlation);

/// <summary>组合风险指标计算。</summary>
public static class PortfolioRiskCalculator
{
    /// <summary>默认观察窗口（交易日）。</summary>
    public const int DefaultLookback = 250;

    /// <summary>无风险利率（年化），夏普用。</summary>
    public const double RiskFreeRate = 0.02d;

    /// <summary>一年交易日数。</summary>
    public const int TradingDaysPerYear = 250;

    /// <summary>
    /// 计算风险指标。
    /// </summary>
    /// <param name="holdings">每只标的的份额与日线。</param>
    /// <param name="benchmark">基准日线（如沪深300），可为空。</param>
    /// <param name="lookback">回看交易日数。</param>
    public static RiskMetrics? Compute(
        IReadOnlyList<(double Shares, BarSeries Series)> holdings,
        BarSeries? benchmark = null,
        int lookback = DefaultLookback)
    {
        var usable = holdings
            .Where(h => h.Shares > 0 && h.Series.Bars.Count > 1)
            .ToList();

        if (usable.Count == 0)
        {
            return null;
        }

        // 取所有标的的日期并集（升序），窗口按最后一个交易日往前截
        var dates = usable
            .SelectMany(h => h.Series.Bars.Select(b => b.Date.Date))
            .Distinct()
            .OrderBy(d => d)
            .ToList();

        if (dates.Count < 3)
        {
            return null;
        }

        var window = dates.Count > lookback + 1 ? dates.Skip(dates.Count - lookback - 1).ToList() : dates;

        // 每只标的：日期 → 收盘（前向填充，停牌也不断序列）
        var lookups = new List<(double Shares, Dictionary<DateTime, double> Map)>();
        foreach (var (shares, series) in usable)
        {
            var map = new Dictionary<DateTime, double>();
            var last = series.Bars[0].Close;
            var index = 0;
            foreach (var date in window)
            {
                while (index < series.Bars.Count && series.Bars[index].Date.Date <= date)
                {
                    last = series.Bars[index].Close;
                    index++;
                }

                map[date] = last;
            }

            lookups.Add((shares, map));
        }

        var values = new List<double>(window.Count);
        foreach (var date in window)
        {
            var total = 0d;
            foreach (var (shares, map) in lookups)
            {
                if (map.TryGetValue(date, out var close))
                {
                    total += shares * close;
                }
            }

            values.Add(total);
        }

        var returns = new List<double>(values.Count);
        for (var i = 1; i < values.Count; i++)
        {
            if (values[i - 1] > 1e-9)
            {
                returns.Add(values[i] / values[i - 1] - 1d);
            }
        }

        if (returns.Count < 2)
        {
            return null;
        }

        var first = values[0];
        var lastValue = values[^1];
        var periodReturn = first > 1e-9 ? lastValue / first - 1d : 0d;
        var days = window.Count - 1;
        var annualReturn = Math.Pow(1d + periodReturn, TradingDaysPerYear / (double)Math.Max(1, days)) - 1d;

        var mean = returns.Average();
        var variance = returns.Sum(r => (r - mean) * (r - mean)) / Math.Max(1, returns.Count - 1);
        var volatility = Math.Sqrt(Math.Max(0d, variance)) * Math.Sqrt(TradingDaysPerYear);

        // 最大回撤
        var peak = values[0];
        var maxDrawdown = 0d;
        foreach (var value in values)
        {
            peak = Math.Max(peak, value);
            if (peak > 1e-9)
            {
                maxDrawdown = Math.Min(maxDrawdown, value / peak - 1d);
            }
        }

        var sharpe = volatility > 1e-9 ? (annualReturn - RiskFreeRate) / volatility : 0d;

        // Beta / 相关性（按日期对齐基准）
        var beta = 0d;
        var correlation = 0d;
        if (benchmark is { Bars.Count: > 1 })
        {
            var benchMap = benchmark.Bars.ToDictionary(b => b.Date.Date, b => b.Close);
            var pairs = new List<(double Portfolio, double Bench)>();
            var prevDate = window[0];
            for (var i = 1; i < window.Count; i++)
            {
                if (values[i - 1] <= 1e-9
                    || !benchMap.TryGetValue(window[i], out var benchNow)
                    || !benchMap.TryGetValue(prevDate, out var benchPrev)
                    || benchPrev <= 1e-9)
                {
                    prevDate = window[i];
                    continue;
                }

                pairs.Add((values[i] / values[i - 1] - 1d, benchNow / benchPrev - 1d));
                prevDate = window[i];
            }

            if (pairs.Count > 2)
            {
                var pMean = pairs.Average(p => p.Portfolio);
                var bMean = pairs.Average(p => p.Bench);
                var cov = pairs.Sum(p => (p.Portfolio - pMean) * (p.Bench - bMean)) / (pairs.Count - 1);
                var bVar = pairs.Sum(p => (p.Bench - bMean) * (p.Bench - bMean)) / (pairs.Count - 1);
                var pVar = pairs.Sum(p => (p.Portfolio - pMean) * (p.Portfolio - pMean)) / (pairs.Count - 1);
                beta = bVar > 1e-12 ? cov / bVar : 0d;
                correlation = bVar > 1e-12 && pVar > 1e-12 ? cov / Math.Sqrt(bVar * pVar) : 0d;
            }
        }

        return new RiskMetrics(
            days,
            window[0],
            window[^1],
            periodReturn,
            annualReturn,
            volatility,
            maxDrawdown,
            sharpe,
            beta,
            correlation);
    }
}
