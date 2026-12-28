using System;
using System.Collections.Generic;
using StockLab.Core.Models;
using StockLab.Core.Services;
using Xunit;

namespace StockLab.Tests;

/// <summary>今日盈亏：今天买入的部分只算买入价到现价。</summary>
public sealed class TodayProfitTests
{
    private static BarSeries MakeSeries(double lastClose)
    {
        var start = new DateTime(2026, 11, 20);
        var bars = new List<Bar>();
        for (var i = 0; i < 10; i++)
        {
            bars.Add(new Bar(start.AddDays(i), 10, 10, 10, i == 9 ? lastClose : 10, 1000));
        }

        return new BarSeries { Symbol = "sh600519", Name = "测试股", Bars = bars };
    }

    private static PortfolioOptions Options() => new() { MaPeriod = 20, BuyDeviation = -5, SellDeviation = 5 };

    [Fact]
    public void DayProfit_WithoutTodayBuy_ShouldUsePrevClose()
    {
        var series = MakeSeries(10);
        var holding = PortfolioService.Compute(new HoldingInput { Symbol = "sh600519", Cost = 9, Shares = 1000 }, series, Options());

        // 昨收 10、现价 = 最后一根收盘 10 → 今日盈亏 0
        Assert.Equal(0, holding.DayProfit, 2);
    }

    [Fact]
    public void DayProfit_TodayBuy_ShouldUseBuyPriceForThatPart()
    {
        var series = MakeSeries(11);   // 现价 11，昨收 10
        var input = new HoldingInput
        {
            Symbol = "sh600519",
            Cost = 9,
            Shares = 1000,
            TodayBuyShares = 1000,
            TodayBuyPrice = 10.8,
        };

        var holding = PortfolioService.Compute(input, series, Options());

        // 全部是今天买的：只算 10.8 → 11，即 +0.2 × 1000 = 200
        Assert.Equal(200, holding.DayProfit, 2);
    }

    [Fact]
    public void DayProfit_PartialTodayBuy_ShouldMixBothBases()
    {
        var series = MakeSeries(11);   // 现价 11，昨收 10
        var input = new HoldingInput
        {
            Symbol = "sh600519",
            Cost = 9,
            Shares = 1000,
            TodayBuyShares = 400,
            TodayBuyPrice = 10.5,
        };

        var holding = PortfolioService.Compute(input, series, Options());

        // 600 股按昨收：1 × 600 = 600；400 股按买入价：0.5 × 400 = 200
        Assert.Equal(800, holding.DayProfit, 2);
    }
}
