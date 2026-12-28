// ********************************************
//  ClassName：       EquityCurve.cs
//  CreateTime：      2026-12-04  16:40
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-04  16:58
//  UpdateAuthor：    DeepSeek
//  ********************************************

using StockLab.Core.Models;

namespace StockLab.Core.Services;

/// <summary>净值曲线上的一个点。</summary>
public sealed record NavPoint(
    DateTime Date,
    double MarketValue,
    double Normalized,
    double BenchmarkNormalized);

/// <summary>净值曲线与复盘指标。</summary>
public sealed class EquityCurveResult
{
    /// <summary>曲线点（按日期升序）。</summary>
    public IReadOnlyList<NavPoint> Points { get; init; } = Array.Empty<NavPoint>();

    /// <summary>区间收益（时间加权）。</summary>
    public double PeriodReturn { get; init; }

    /// <summary>同期基准收益（沪深300）。</summary>
    public double BenchmarkReturn { get; init; }

    /// <summary>超额收益。</summary>
    public double ExcessReturn => PeriodReturn - BenchmarkReturn;

    /// <summary>最大回撤（负数）。</summary>
    public double MaxDrawdown { get; init; }

    /// <summary>上涨交易日占比。</summary>
    public double WinRate { get; init; }

    /// <summary>样本交易日数。</summary>
    public int Days => Points.Count;

    /// <summary>是否为空。</summary>
    public bool IsEmpty => Points.Count < 2;
}

/// <summary>
/// 组合净值曲线（时间加权口径）：
/// - 按成交记录还原每个交易日的持股数量，用当日收盘估值；
/// - 买入视为外部资金流入、卖出视为流出，用「份额」吸收资金变动，
///   因此加仓不会把净值顶高、卖出也不会把净值砸低，曲线只反映投资表现；
/// - 基准（沪深300）从同一天起算，便于对比超额收益。
/// </summary>
public static class EquityCurve
{
    /// <summary>
    /// 计算净值曲线。
    /// </summary>
    /// <param name="trades">成交记录。</param>
    /// <param name="barsBySymbol">每个标的的日线（升序）。</param>
    /// <param name="benchmark">基准日线（可空）。</param>
    public static EquityCurveResult Compute(
        IReadOnlyList<TradeEntry> trades,
        IReadOnlyDictionary<string, IReadOnlyList<Bar>> barsBySymbol,
        IReadOnlyList<Bar>? benchmark = null)
    {
        if (barsBySymbol.Count == 0)
        {
            return new EquityCurveResult();
        }

        // 1) 交易日集合：所有标的日线日期的并集
        var dates = barsBySymbol.Values
            .SelectMany(b => b.Select(x => x.Date.Date))
            .Distinct()
            .OrderBy(d => d)
            .ToList();

        if (dates.Count < 2)
        {
            return new EquityCurveResult();
        }

        // 2) 每个标的：日期 → 收盘价
        var closes = barsBySymbol.ToDictionary(
            kv => kv.Key,
            kv => kv.Value
                .GroupBy(b => b.Date.Date)
                .ToDictionary(g => g.Key, g => g.Last().Close),
            StringComparer.OrdinalIgnoreCase);

        // 3) 每日持股变化与成交价（用于折算资金流）
        var flows = trades
            .Where(t => t.Shares > 0 && t.Price > 0)
            .GroupBy(t => (t.Symbol, Date: t.Date.Date))
            .Select(g => new DayFlow(
                g.Key.Symbol,
                g.Key.Date,
                g.Sum(x => x.Side == TradeSide.Buy ? x.Shares : -x.Shares),
                g.Sum(x => x.Side == TradeSide.Buy ? x.Shares * x.Price + x.Fee : -(x.Shares * x.Price - x.Fee))))
            .OrderBy(f => f.Date)
            .ToList();

        // 窗口第一根 K 线之前的成交（只用于确定初始持股，不参与份额折算）
        var points = new List<NavPoint>(dates.Count);
        var shares = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        var units = 0d;
        var unitNav = 1d;
        var preWindowFlows = flows.Where(f => f.Date < dates[0]).ToList();


        foreach (var date in dates)
        {
            var dayFlows = flows.Where(f => f.Date == date).ToList();

            // 首次循环：把窗口开始之前的成交一次性补上（例如手工录入的持仓按"很早买入"处理）
            if (points.Count == 0 && preWindowFlows.Count > 0)
            {
                foreach (var flow in preWindowFlows)
                {
                    shares.TryGetValue(flow.Symbol, out var initial);
                    shares[flow.Symbol] = Math.Max(0d, initial + flow.Shares);
                }
            }

            foreach (var flow in dayFlows)
            {
                shares.TryGetValue(flow.Symbol, out var current);
                shares[flow.Symbol] = Math.Max(0d, current + flow.Shares);
            }

            var value = 0d;
            foreach (var (symbol, qty) in shares)
            {
                if (qty <= 1e-9)
                {
                    continue;
                }

                if (closes.TryGetValue(symbol, out var map) && map.TryGetValue(date, out var close) && close > 0)
                {
                    value += qty * close;
                }
            }

            if (value <= 0)
            {
                continue;
            }

            if (units <= 1e-9)
            {
                // 首个有市值的交易日：份额 = 市值，净值 = 1
                units = value;
                unitNav = 1d;
            }
            else
            {
                var flowAmount = dayFlows.Sum(f => f.Amount);
                if (Math.Abs(flowAmount) > 1e-9)
                {
                    units += flowAmount / Math.Max(unitNav, 1e-9);
                }

                unitNav = units > 1e-9 ? value / units : unitNav;
            }

            points.Add(new NavPoint(date, value, unitNav, 1d));
        }

        if (points.Count < 2)
        {
            return new EquityCurveResult();
        }

        // 4) 基准归一：从曲线首日开始
        var benchMap = benchmark?
            .GroupBy(b => b.Date.Date)
            .ToDictionary(g => g.Key, g => g.Last().Close)
            ?? new Dictionary<DateTime, double>();

        var benchBase = 0d;
        if (benchMap.Count > 0)
        {
            foreach (var point in points)
            {
                if (benchMap.TryGetValue(point.Date, out var b0) && b0 > 0)
                {
                    benchBase = b0;
                    break;
                }
            }
        }

        var normalized = new List<NavPoint>(points.Count);
        foreach (var point in points)
        {
            var benchNav = 1d;
            if (benchBase > 1e-9 && benchMap.TryGetValue(point.Date, out var bc) && bc > 0)
            {
                benchNav = bc / benchBase;
            }

            normalized.Add(point with { BenchmarkNormalized = benchNav });
        }

        // 5) 复盘指标
        var peak = double.MinValue;
        var maxDrawdown = 0d;
        foreach (var point in normalized)
        {
            var value = point.Normalized;
            if (value > peak)
            {
                peak = value;
            }

            if (peak > 1e-9)
            {
                var drawdown = value / peak - 1d;
                if (drawdown < maxDrawdown)
                {
                    maxDrawdown = drawdown;
                }
            }
        }

        var upDays = 0;
        for (var i = 1; i < normalized.Count; i++)
        {
            if (normalized[i].Normalized > normalized[i - 1].Normalized)
            {
                upDays++;
            }
        }

        var last = normalized[^1];
        return new EquityCurveResult
        {
            Points = normalized,
            PeriodReturn = last.Normalized - 1d,
            BenchmarkReturn = last.BenchmarkNormalized - 1d,
            MaxDrawdown = maxDrawdown,
            WinRate = normalized.Count > 1 ? (double)upDays / (normalized.Count - 1) : 0d,
        };
    }

    /// <summary>某标的某日的资金流（买入为正、卖出为负）。</summary>
    private sealed record DayFlow(string Symbol, DateTime Date, double Shares, double Amount);
}
