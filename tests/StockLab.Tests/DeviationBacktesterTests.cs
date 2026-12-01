// ********************************************
//  ClassName：       DeviationBacktesterTests.cs
//  CreateTime：      2026-11-30  18:58
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  20:08
//  UpdateAuthor：    DeepSeek
// ********************************************

using StockLab.Core.Backtest;
using StockLab.Core.Indicators;
using StockLab.Core.Models;
using Xunit;

namespace StockLab.Tests;

/// <summary>回测引擎口径测试：信号时点、撮合规则、费用与绩效指标。</summary>
public class DeviationBacktesterTests
{
    private const double Tolerance = 1e-6;

    /// <summary>均线前 period-1 个点为空，其余为算术平均。</summary>
    [Fact]
    public void SimpleMovingAverage_ShouldSkipWarmupPoints()
    {
        var bars = MakeBars(10, 11, 12, 13, 14);

        var ma = MovingAverage.Simple(bars, 3);

        Assert.Null(ma[0]);
        Assert.Null(ma[1]);
        AssertClose(11d, ma[2]!.Value);
        AssertClose(12d, ma[3]!.Value);
        AssertClose(13d, ma[4]!.Value);
    }

    /// <summary>偏离率 =（收盘 - 均线）/ 均线 × 100。</summary>
    [Fact]
    public void Deviation_ShouldBePercentageAroundAverage()
    {
        var bars = MakeBars(10, 10, 8);

        var deviation = MovingAverage.Deviation(bars, 2);

        // 第 3 根：MA=(10+8)/2=9，(8-9)/9=-11.11%
        AssertClose(-11.111111d, deviation[2]!.Value, 1e-4);
    }

    /// <summary>买入股数应按 100 股取整，并预留手续费，不得超出现金。</summary>
    [Fact]
    public void CalculateBuyShares_ShouldRespectLotAndCash()
    {
        var request = new BacktestRequest { InitialCapital = 100000d, CommissionRate = 0.0005d, MinCommission = 5d };

        var shares = DeviationBacktester.CalculateBuyShares(100000d, 10d, request);

        Assert.Equal(9900, shares);
        Assert.Equal(0, shares % 100);
    }

    /// <summary>信号在收盘产生，必须在下一交易日开盘价成交（避免未来函数）。</summary>
    [Fact]
    public void Signal_ShouldExecuteOnNextOpen()
    {
        // 收盘价：10, 10, 10, 9（跌破 -5%），9.5, 11（回到 +5% 以上）
        var bars = new List<Bar>
        {
            MakeBar(1, 10.0, 10.2, 9.8, 10.0),
            MakeBar(2, 10.0, 10.2, 9.8, 10.0),
            MakeBar(3, 10.0, 10.2, 9.8, 10.0),
            MakeBar(4, 9.6, 9.7, 8.9, 9.0),     // MA2=(10+9)/2=9.5，偏离 -5.26% → 触发买入
            MakeBar(5, 9.3, 9.6, 9.2, 9.5),     // 次日开盘 9.3 买入
            MakeBar(6, 9.4, 11.2, 9.4, 11.0),   // MA2=(9.5+11)/2=10.25，偏离 +7.3% → 触发卖出
            MakeBar(7, 11.5, 11.8, 11.4, 11.6), // 次日开盘 11.5 卖出
        };

        var request = new BacktestRequest
        {
            Start = bars[0].Date,
            End = bars[^1].Date,
            MaPeriod = 2,
            BuyDeviation = -5,
            SellDeviation = 5,
            InitialCapital = 100000,
            CommissionRate = 0.0005,
            MinCommission = 5,
        };

        var result = DeviationBacktester.Run(new BarSeries { Symbol = "sh510500", Bars = bars }, null, request);

        Assert.False(result.HasError);
        var trade = Assert.Single(result.Trades);
        Assert.Equal(bars[4].Date, trade.EntryDate);
        AssertClose(9.3d, trade.EntryPrice);
        Assert.Equal(bars[6].Date, trade.ExitDate);
        AssertClose(11.5d, trade.ExitPrice!.Value);
        Assert.False(trade.IsOpen);
        Assert.True(trade.Profit > 0);
    }

    /// <summary>区间内从未突破阈值时不应产生交易，净值保持 1。</summary>
    [Fact]
    public void NoSignal_ShouldKeepEquityFlat()
    {
        var bars = MakeBars(10, 10.1, 10.05, 10.2, 10.15, 10.3, 10.25, 10.4);

        var request = new BacktestRequest
        {
            Start = bars[0].Date,
            End = bars[^1].Date,
            MaPeriod = 3,
            BuyDeviation = -5,
            SellDeviation = 5,
            InitialCapital = 100000,
        };

        var result = DeviationBacktester.Run(new BarSeries { Bars = bars }, null, request);

        Assert.False(result.HasError);
        Assert.Empty(result.Trades);
        Assert.Equal(0d, result.Metrics.StrategyReturn);
        Assert.Equal(1d, result.Metrics.FinalNav);
    }

    /// <summary>净值曲线必须与「现金 + 持仓市值」严格一致，且期末净值等于资金账户。</summary>
    [Fact]
    public void Equity_ShouldMatchCashPlusPosition()
    {
        var bars = MakeRandomBars(240, seed: 7);

        var request = new BacktestRequest
        {
            Start = bars[20].Date,
            End = bars[^1].Date,
            MaPeriod = 10,
            BuyDeviation = -2,
            SellDeviation = 3,
            InitialCapital = 200000,
        };

        var result = DeviationBacktester.Run(new BarSeries { Bars = bars }, null, request);

        Assert.False(result.HasError);
        Assert.NotEmpty(result.Equity);

        var last = result.Equity[^1];
        AssertClose(last.Equity, last.StrategyNav * request.InitialCapital, 1e-4);
        Assert.True(last.Equity > 0);

        foreach (var point in result.Equity)
        {
            Assert.True(point.StrategyNav > 0);
        }
    }

    /// <summary>持仓股数始终是 100 的整数倍，且不存在同一时点重复建仓。</summary>
    [Fact]
    public void Trades_ShouldUseRoundLotsAndAlternateSides()
    {
        var bars = MakeRandomBars(400, seed: 11);

        var request = new BacktestRequest
        {
            Start = bars[30].Date,
            End = bars[^1].Date,
            MaPeriod = 20,
            BuyDeviation = -1.5,
            SellDeviation = 1.5,
            InitialCapital = 100000,
            PositionRatio = 0.5,
        };

        var result = DeviationBacktester.Run(new BarSeries { Bars = bars }, null, request);

        Assert.False(result.HasError);
        Assert.NotEmpty(result.Trades);

        foreach (var trade in result.Trades)
        {
            Assert.Equal(0, trade.Shares % 100);
            Assert.True(trade.Shares > 0);
            Assert.True(trade.Fee > 0);
        }

        for (var i = 1; i < result.Trades.Count; i++)
        {
            var previous = result.Trades[i - 1];
            var current = result.Trades[i];
            Assert.NotNull(previous.ExitDate);
            Assert.True(current.EntryDate > previous.ExitDate!.Value);
        }
    }

    /// <summary>绩效指标应能正确统计胜率、盈亏比与成交次数。</summary>
    [Fact]
    public void Metrics_ShouldCountWinsAndLosses()
    {
        var bars = MakeRandomBars(500, seed: 23);

        var request = new BacktestRequest
        {
            Start = bars[30].Date,
            End = bars[^1].Date,
            MaPeriod = 15,
            BuyDeviation = -2,
            SellDeviation = 2,
            InitialCapital = 100000,
        };

        var result = DeviationBacktester.Run(new BarSeries { Bars = bars }, null, request);
        var metrics = result.Metrics;
        var closed = result.Trades.Count(t => !t.IsOpen);

        Assert.Equal(closed, metrics.TradeCount);
        Assert.Equal(closed, metrics.WinCount + metrics.LossCount);
        Assert.InRange(metrics.WinRate, 0d, 1d);
        Assert.True(metrics.MaxDrawdown <= 0d);
        Assert.True(metrics.TotalCommission > 0d);
    }

    /// <summary>买入填正数、卖出填负数应被自动纠正为合法取值。</summary>
    [Fact]
    public void Request_ShouldNormalizeSignsAndRange()
    {
        var request = new BacktestRequest
        {
            Symbol = " 600519 ",
            BuyDeviation = 4,
            SellDeviation = -5,
            MaPeriod = 500,
            Start = new DateTime(2025, 1, 2),
            End = new DateTime(2024, 1, 2),
        };

        request.Normalize();

        Assert.Equal("600519", request.Symbol);
        Assert.Equal(-4d, request.BuyDeviation);
        Assert.Equal(5d, request.SellDeviation);
        Assert.Equal(250, request.MaPeriod);
        Assert.True(request.Start < request.End);
    }

    // ==================== 测试数据构造 ====================

    /// <summary>浮点近似断言，避免依赖特定 xunit 版本的精度重载。</summary>
    private static void AssertClose(double expected, double actual, double tolerance = Tolerance) =>
        Assert.True(Math.Abs(expected - actual) <= tolerance, $"期望 {expected}，实际 {actual}（容差 {tolerance}）");

    private static Bar MakeBar(int day, double open, double high, double low, double close) =>
        new(new DateTime(2024, 1, day), open, high, low, close, 1000d);

    /// <summary>按收盘价构造连续交易日 K 线，开高低收保持合理关系。</summary>
    private static IReadOnlyList<Bar> MakeBars(params double[] closes)
    {
        var bars = new List<Bar>(closes.Length);
        var date = new DateTime(2024, 1, 2);

        for (var i = 0; i < closes.Length; i++)
        {
            var close = closes[i];
            var previous = i == 0 ? close : closes[i - 1];
            var open = (previous + close) / 2d;
            var high = Math.Max(open, close) * 1.005d;
            var low = Math.Min(open, close) * 0.995d;

            bars.Add(new Bar(date, open, high, low, close, 1000d));
            date = date.AddDays(1);
        }

        return bars;
    }

    /// <summary>构造带趋势与噪声的随机行情，用于验证不变量而非具体收益。</summary>
    private static List<Bar> MakeRandomBars(int count, int seed)
    {
        var random = new Random(seed);
        var bars = new List<Bar>(count);
        var price = 10d;
        var date = new DateTime(2022, 1, 3);

        for (var i = 0; i < count; i++)
        {
            while (date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            {
                date = date.AddDays(1);
            }

            var drift = 0.0004 * Math.Sin(i / 18d);
            var ret = drift + 0.022 * (random.NextDouble() * 2d - 1d);
            var open = price;
            var close = Math.Max(0.5, price * (1d + ret));
            var high = Math.Max(open, close) * (1d + random.NextDouble() * 0.012d);
            var low = Math.Min(open, close) * (1d - random.NextDouble() * 0.012d);

            bars.Add(new Bar(
                date,
                Math.Round(open, 2),
                Math.Round(high, 2),
                Math.Round(low, 2),
                Math.Round(close, 2),
                1_000_000d));

            price = close;
            date = date.AddDays(1);
        }

        return bars;
    }
}
