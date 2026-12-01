// ********************************************
//  ClassName：       PortfolioServiceTests.cs
//  CreateTime：      2026-11-30  23:00
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  23:08
//  UpdateAuthor：    DeepSeek
// ********************************************

using StockLab.Core.Models;
using StockLab.Core.Services;
using Xunit;

namespace StockLab.Tests;

/// <summary>持仓看板计算测试：盈亏、日 / 月收益、周期收益、量比与偏离率。</summary>
public class PortfolioServiceTests
{
    private const double Tolerance = 1e-6;

    /// <summary>市值、成本、盈亏、日涨幅与偏离率应按录入成本与最新收盘价计算。</summary>
    [Fact]
    public void Compute_ShouldProduceProfitAndDeviation()
    {
        var options = new PortfolioOptions { MaPeriod = 20, BuyDeviation = -10, SellDeviation = 10 };
        var series = new BarSeries { Symbol = "sh600000", Name = "浦发银行", Bars = MakeBars(80, 10d, 0.1d) };
        var input = new HoldingInput { Symbol = "sh600000", Cost = 15d, Shares = 1000d };

        var metrics = PortfolioService.Compute(input, series, options);

        Assert.False(metrics.HasError);
        Assert.Equal(17.9d, metrics.Price, Tolerance);
        Assert.Equal(17900d, metrics.MarketValue, Tolerance);
        Assert.Equal(15000d, metrics.CostValue, Tolerance);
        Assert.Equal(2900d, metrics.Profit, Tolerance);
        Assert.Equal(0.193333d, metrics.ProfitRate, 1e-4);
        Assert.Equal(100d, metrics.DayProfit, Tolerance);
        Assert.Equal(5.60d, metrics.Deviation, 0.02d);
        Assert.Equal("持有区", metrics.Signal);
    }

    /// <summary>周期收益应取「当前价 / N 个交易日前收盘 - 1」，数据不足时返回 空。</summary>
    [Fact]
    public void Compute_ShouldCalculatePeriodReturns()
    {
        var options = new PortfolioOptions { MaPeriod = 10, Periods = new[] { 5, 10, 20, 60 } };
        var bars = MakeBars(80, 10d, 0.1d);
        var series = new BarSeries { Symbol = "sh600000", Bars = bars };

        var metrics = PortfolioService.Compute(new HoldingInput { Symbol = "sh600000", Cost = 10d, Shares = 100d }, series, options);

        var last = bars[^1].Close;
        Assert.Equal(last / bars[^6].Close - 1d, metrics.PeriodReturns[0]!.Value, Tolerance);
        Assert.Equal(last / bars[^11].Close - 1d, metrics.PeriodReturns[1]!.Value, Tolerance);
        Assert.Equal(last / bars[^21].Close - 1d, metrics.PeriodReturns[2]!.Value, Tolerance);
        Assert.Equal(last / bars[^61].Close - 1d, metrics.PeriodReturns[3]!.Value, Tolerance);
    }

    /// <summary>数据不足时周期收益应为空值而不是抛异常。</summary>
    [Fact]
    public void Compute_WhenHistoryShort_ShouldReturnNullPeriods()
    {
        var options = new PortfolioOptions { MaPeriod = 5, Periods = new[] { 5, 60 } };
        var series = new BarSeries { Symbol = "sh600000", Bars = MakeBars(20, 10d, 0.5d) };

        var metrics = PortfolioService.Compute(new HoldingInput { Symbol = "sh600000", Cost = 10d, Shares = 100d }, series, options);

        Assert.NotNull(metrics.PeriodReturns[0]);
        Assert.Null(metrics.PeriodReturns[1]);
    }

    /// <summary>月收益应以上月最后一个交易日的收盘价为基准。</summary>
    [Fact]
    public void Compute_ShouldUsePreviousMonthCloseAsMonthBase()
    {
        var options = new PortfolioOptions { MaPeriod = 10 };
        var bars = MakeBars(90, 20d, 0.2d);
        var series = new BarSeries { Symbol = "sh600000", Bars = bars };

        var metrics = PortfolioService.Compute(new HoldingInput { Symbol = "sh600000", Cost = 20d, Shares = 100d }, series, options);

        var lastDate = bars[^1].Date;
        var monthStart = new DateTime(lastDate.Year, lastDate.Month, 1);
        var monthBase = bars.Last(b => b.Date < monthStart).Close;

        Assert.Equal(lastDate, metrics.TradeDate);
        Assert.Equal(bars[^1].Close / monthBase - 1d, metrics.MonthChange, Tolerance);
        Assert.Equal((bars[^1].Close - monthBase) * 100d, metrics.MonthProfit, 1e-4);

        // 月基准价 / 日期应可追溯，且「本月之前累计 = 总盈亏 − 本月浮动」
        Assert.Equal(monthBase, metrics.MonthBasePrice, Tolerance);
        Assert.Equal(bars.Last(b => b.Date < monthStart).Date, metrics.MonthBaseDate);
        Assert.Equal(metrics.Profit - metrics.MonthProfit, metrics.ProfitBeforeMonth, 1e-6);
    }

    /// <summary>量比 = 当日成交量 / 前 5 日均量；偏离率触阈时应给出买入 / 卖出信号。</summary>
    [Fact]
    public void Compute_ShouldCalculateVolumeRatioAndSignal()
    {
        var options = new PortfolioOptions { MaPeriod = 5, BuyDeviation = -3, SellDeviation = 3 };
        var bars = MakeBars(30, 10d, 0.01d);

        // 前 29 天成交量 1000，最后一天放大到 4000
        for (var i = 0; i < bars.Count; i++)
        {
            bars[i] = bars[i] with { Volume = i == bars.Count - 1 ? 4000d : 1000d };
        }

        // 制造一次急跌，使偏离率跌破买入阈值
        var last = bars[^1];
        bars[^1] = last with { Close = last.Close * 0.9d };

        var metrics = PortfolioService.Compute(
            new HoldingInput { Symbol = "sh600000", Cost = 10d, Shares = 100d },
            new BarSeries { Symbol = "sh600000", Bars = bars },
            options);

        Assert.Equal(4d, metrics.VolumeRatio, 0.01d);
        Assert.Equal(1000d, metrics.AvgVolume5, Tolerance);
        Assert.True(metrics.Deviation < -3d);
        Assert.Equal("买入区", metrics.Signal);
    }

    /// <summary>组合汇总应累加市值 / 成本 / 盈亏，并按市值回填权重。</summary>
    [Fact]
    public void Snapshot_ShouldAggregateTotalsAndWeights()
    {
        var options = new PortfolioOptions { MaPeriod = 10 };

        var first = PortfolioService.Compute(
            new HoldingInput { Symbol = "sh600000", Cost = 10d, Shares = 1000d },
            new BarSeries { Symbol = "sh600000", Bars = MakeBars(30, 10d, 0.1d) },
            options);

        var second = PortfolioService.Compute(
            new HoldingInput { Symbol = "sz000001", Cost = 20d, Shares = 500d },
            new BarSeries { Symbol = "sz000001", Bars = MakeBars(30, 15d, 0.05d) },
            options);

        var snapshot = PortfolioSnapshot.Create(new[] { first, second }, options);

        Assert.Equal(first.MarketValue + second.MarketValue, snapshot.Totals.MarketValue, 1e-4);
        Assert.Equal(first.CostValue + second.CostValue, snapshot.Totals.CostValue, 1e-4);
        Assert.Equal(2, snapshot.Totals.Count);
        Assert.Equal(1d, first.Weight + second.Weight, 1e-9);
    }

    /// <summary>取数失败的行应保留在结果里并标记错误，不计入汇总。</summary>
    [Fact]
    public void Snapshot_ShouldSkipFailedHoldings()
    {
        var failed = HoldingMetrics.Failed(new HoldingInput { Symbol = "sh999999", Cost = 1d, Shares = 100d }, "无数据");
        var ok = PortfolioService.Compute(
            new HoldingInput { Symbol = "sh600000", Cost = 10d, Shares = 100d },
            new BarSeries { Symbol = "sh600000", Bars = MakeBars(30, 10d, 0.1d) },
            new PortfolioOptions { MaPeriod = 10 });

        var snapshot = PortfolioSnapshot.Create(new[] { failed, ok }, new PortfolioOptions());

        Assert.Equal(2, snapshot.Totals.Count);
        Assert.Equal(1, snapshot.Totals.ErrorCount);
        Assert.Equal(ok.MarketValue, snapshot.Totals.MarketValue, 1e-4);
        Assert.True(failed.HasError);
    }

    /// <summary>参数归一化：取反写反的阈值、限定周期范围。</summary>
    [Fact]
    public void Options_ShouldNormalize()
    {
        var options = new PortfolioOptions { MaPeriod = 999, BuyDeviation = 3, SellDeviation = -4, Periods = new[] { 0, 5, 5, 300 } };

        options.Normalize();

        Assert.Equal(250, options.MaPeriod);
        Assert.Equal(-3d, options.BuyDeviation);
        Assert.Equal(4d, options.SellDeviation);
        Assert.Equal(new[] { 5 }, options.Periods);
    }

    // ==================== 测试数据构造 ====================

    private static List<Bar> MakeBars(int count, double start, double step)
    {
        var bars = new List<Bar>(count);
        var date = new DateTime(2024, 1, 1);

        for (var i = 0; i < count; i++)
        {
            var close = start + step * i;
            bars.Add(new Bar(date.AddDays(i), close, close + 0.05d, close - 0.05d, close, 1000d));
        }

        return bars;
    }
}
