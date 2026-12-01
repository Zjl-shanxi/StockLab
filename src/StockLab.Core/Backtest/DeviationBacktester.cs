// ********************************************
//  ClassName：       DeviationBacktester.cs
//  CreateTime：      2026-11-30  16:05
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  16:12
//  UpdateAuthor：    DeepSeek
// ********************************************

using StockLab.Core.Indicators;
using StockLab.Core.Models;

namespace StockLab.Core.Backtest;

/// <summary>
/// 偏离率回测引擎。
/// <para>
/// 核心规则（与「收盘产生信号、次日开盘成交」的口径一致，避免未来函数）：
/// 每个交易日收盘后计算偏离率 =（收盘价 - MA）/ MA × 100；
/// 空仓且偏离率 ≤ 买入阈值时，于下一交易日开盘价买入；
/// 持仓且偏离率 ≥ 卖出阈值时，于下一交易日开盘价卖出。
/// </para>
/// <para>成交按 A 股规则处理：100 股整数倍、双边佣金、卖出印花税、最低佣金。</para>
/// </summary>
public static class DeviationBacktester
{
    /// <summary>
    /// 执行一次回测。
    /// </summary>
    /// <param name="stock">标的日线（需包含回测起点之前足够长的数据，用于均线预热）。</param>
    /// <param name="benchmark">基准指数日线，可为 null（此时基准收益记 0）。</param>
    /// <param name="request">回测参数。</param>
    public static BacktestResult Run(BarSeries stock, BarSeries? benchmark, BacktestRequest request)
    {
        request.Normalize();

        if (stock.IsEmpty)
        {
            return BacktestResult.Failed(request, "未获取到行情数据，请检查代码是否正确或切换数据源。");
        }

        var bars = stock.Bars;
        if (bars.Count <= request.MaPeriod + 1)
        {
            return BacktestResult.Failed(request, $"行情仅有 {bars.Count} 个交易日，不足以计算 MA{request.MaPeriod}。");
        }

        var ma = MovingAverage.Simple(bars, request.MaPeriod);

        // 回测区间：日期落在 [Start, End] 且均线可用的交易日
        var window = new List<int>();
        for (var i = 0; i < bars.Count; i++)
        {
            var date = bars[i].Date.Date;
            if (date < request.Start.Date || date > request.End.Date)
            {
                continue;
            }

            if (ma[i] is null)
            {
                continue;
            }

            window.Add(i);
        }

        if (window.Count < 2)
        {
            return BacktestResult.Failed(request, "回测区间内可用交易日不足（可能起点太早或均线周期过长），请调整参数。");
        }

        var warnings = new List<string>();
        var deviations = new List<DeviationPoint>(window.Count);
        var equity = new List<EquityPoint>(window.Count);
        var trades = new List<TradeRecord>();

        var capital = request.InitialCapital;
        var cash = capital;
        var shares = 0L;
        var pending = 0;
        var exposureDays = 0;
        var totalFee = 0d;
        var buySignals = 0;
        var sellSignals = 0;

        // 建仓快照
        var entryDate = default(DateTime);
        var entryPrice = 0d;
        var entryDeviation = 0d;
        var entryAmount = 0d;
        var entryFee = 0d;
        var entryWindowIndex = -1;

        var stockBase = bars[window[0]].Close;
        var benchBase = BenchmarkBase(benchmark, bars[window[0]].Date);
        var lastClose = stockBase;
        var lastDeviation = 0d;

        for (var j = 0; j < window.Count; j++)
        {
            var k = window[j];
            var bar = bars[k];
            var maValue = ma[k]!.Value;
            var deviation = maValue > 1e-9 ? (bar.Close - maValue) / maValue * 100d : 0d;

            // ---------- 1. 执行上一交易日收盘产生的信号（本日开盘价成交） ----------
            if (pending == 1 && shares == 0)
            {
                var price = bar.Open;
                var qty = CalculateBuyShares(cash, price, request);
                if (qty > 0)
                {
                    var amount = qty * price;
                    var fee = CalculateFee(amount, request, isSell: false);
                    cash -= amount + fee;
                    totalFee += fee;
                    shares = qty;
                    entryDate = bar.Date;
                    entryPrice = price;
                    entryDeviation = lastDeviation;
                    entryAmount = amount;
                    entryFee = fee;
                    entryWindowIndex = j;
                }
                else
                {
                    warnings.Add($"{bar.Date:yyyy-MM-dd} 触发买入信号，但可用资金不足 1 手，已跳过该次买入。");
                }
            }
            else if (pending == -1 && shares > 0)
            {
                var price = bar.Open;
                var amount = shares * price;
                var fee = CalculateFee(amount, request, isSell: true);
                var proceeds = amount - fee;
                cash += proceeds;
                totalFee += fee;

                var profit = proceeds - entryAmount - entryFee;
                trades.Add(new TradeRecord
                {
                    No = trades.Count + 1,
                    EntryDate = entryDate,
                    EntryPrice = entryPrice,
                    EntryDeviation = entryDeviation,
                    ExitDate = bar.Date,
                    ExitPrice = price,
                    ExitDeviation = lastDeviation,
                    Shares = shares,
                    EntryAmount = entryAmount,
                    ExitAmount = amount,
                    Fee = entryFee + fee,
                    Profit = profit,
                    ReturnRate = entryAmount > 1e-9 ? profit / (entryAmount + entryFee) : 0d,
                    HoldingDays = Math.Max(1, j - entryWindowIndex),
                    IsOpen = false,
                });

                shares = 0;
            }

            pending = 0;

            // ---------- 2. 收盘记录偏离率与净值 ----------
            lastClose = bar.Close;
            lastDeviation = deviation;

            var equityValue = cash + shares * bar.Close;
            var benchNav = benchBase > 1e-9 ? BenchmarkClose(benchmark, bar.Date) / benchBase : 1d;

            deviations.Add(new DeviationPoint(bar.Date, bar.Close, maValue, deviation, shares > 0));
            equity.Add(new EquityPoint(
                bar.Date,
                equityValue,
                capital > 1e-9 ? equityValue / capital : 1d,
                benchNav,
                stockBase > 1e-9 ? bar.Close / stockBase : 1d));

            if (shares > 0)
            {
                exposureDays++;
            }

            // ---------- 3. 收盘评估信号（最后一日不再产生新信号） ----------
            if (j >= window.Count - 1)
            {
                continue;
            }

            if (shares == 0 && deviation <= request.BuyDeviation)
            {
                pending = 1;
                buySignals++;
            }
            else if (shares > 0 && deviation >= request.SellDeviation)
            {
                pending = -1;
                sellSignals++;
            }
        }

        // ---------- 期末仍持仓：记为「持仓中」 ----------
        if (shares > 0)
        {
            var lastBar = bars[window[^1]];
            var markAmount = shares * lastBar.Close;
            var profit = markAmount - entryAmount - entryFee;
            trades.Add(new TradeRecord
            {
                No = trades.Count + 1,
                EntryDate = entryDate,
                EntryPrice = entryPrice,
                EntryDeviation = entryDeviation,
                ExitDate = null,
                ExitPrice = lastBar.Close,
                ExitDeviation = lastDeviation,
                Shares = shares,
                EntryAmount = entryAmount,
                ExitAmount = markAmount,
                Fee = entryFee,
                Profit = profit,
                ReturnRate = entryAmount > 1e-9 ? profit / (entryAmount + entryFee) : 0d,
                HoldingDays = Math.Max(1, window.Count - 1 - entryWindowIndex),
                IsOpen = true,
            });
        }

        if (benchmark is null || benchmark.IsEmpty)
        {
            warnings.Add("未获取到基准指数数据，基准收益按 0 计。");
        }

        var result = new BacktestResult
        {
            Request = request,
            Stock = stock,
            Benchmark = benchmark,
            Deviations = deviations,
            Equity = equity,
            Trades = trades,
            Warnings = warnings,
            DeviationStats = BuildDeviationStats(deviations, buySignals, sellSignals),
        };

        result.Metrics = PerformanceCalculator.Calculate(request, equity, deviations, trades);
        return result;
    }

    /// <summary>
    /// 计算买入股数：按可用资金 × 仓位比例，取整到最小交易单位，并预留手续费。
    /// </summary>
    internal static long CalculateBuyShares(double cash, double price, BacktestRequest request)
    {
        if (price <= 0 || cash <= 0)
        {
            return 0;
        }

        var budget = cash * request.PositionRatio;
        var lotCost = price * request.LotSize;
        var lots = (long)Math.Floor(budget / lotCost);

        while (lots > 0)
        {
            var amount = lots * request.LotSize * price;
            if (amount + CalculateFee(amount, request, isSell: false) <= cash + 1e-9)
            {
                break;
            }

            lots--;
        }

        return Math.Max(0, lots) * request.LotSize;
    }

    /// <summary>
    /// 计算单边成交费用：佣金（不低于最低佣金）+ 卖出印花税。
    /// </summary>
    internal static double CalculateFee(double amount, BacktestRequest request, bool isSell)
    {
        if (amount <= 0)
        {
            return 0d;
        }

        var fee = Math.Max(amount * request.CommissionRate, request.MinCommission);
        if (isSell)
        {
            fee += amount * request.StampDutyRate;
        }

        return fee;
    }

    private static double BenchmarkBase(BarSeries? benchmark, DateTime date)
    {
        if (benchmark is null || benchmark.IsEmpty)
        {
            return 0d;
        }

        var idx = benchmark.IndexOf(date);
        if (idx < 0)
        {
            idx = benchmark.IndexAtOrBefore(date);
        }

        return idx >= 0 ? benchmark.Bars[idx].Close : 0d;
    }

    private static double BenchmarkClose(BarSeries? benchmark, DateTime date)
    {
        if (benchmark is null || benchmark.IsEmpty)
        {
            return 0d;
        }

        var idx = benchmark.IndexAtOrBefore(date);
        return idx >= 0 ? benchmark.Bars[idx].Close : 0d;
    }

    private static DeviationStats BuildDeviationStats(
        IReadOnlyList<DeviationPoint> points,
        int buySignals,
        int sellSignals)
    {
        var stats = new DeviationStats
        {
            BuySignals = buySignals,
            SellSignals = sellSignals,
        };

        if (points.Count == 0)
        {
            return stats;
        }

        var last = points[^1];
        stats.Current = last.Deviation;
        stats.CurrentDate = last.Date;

        var max = double.MinValue;
        var min = double.MaxValue;
        var sum = 0d;
        var above = 0;

        foreach (var p in points)
        {
            if (p.Deviation > max)
            {
                max = p.Deviation;
                stats.MaxDate = p.Date;
            }

            if (p.Deviation < min)
            {
                min = p.Deviation;
                stats.MinDate = p.Date;
            }

            sum += p.Deviation;
            if (p.Deviation >= 0)
            {
                above++;
            }
        }

        stats.Max = max;
        stats.Min = min;
        stats.Mean = sum / points.Count;
        stats.AboveMaRatio = (double)above / points.Count;

        var variance = points.Sum(p => (p.Deviation - stats.Mean) * (p.Deviation - stats.Mean)) / points.Count;
        stats.Std = Math.Sqrt(variance);

        return stats;
    }
}
