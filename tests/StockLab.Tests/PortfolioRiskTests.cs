using System;
using System.Collections.Generic;
using StockLab.Core.Models;
using StockLab.Core.Services;
using Xunit;

namespace StockLab.Tests;

/// <summary>组合风险指标：用当前份额 + 历史收盘价反推。</summary>
public sealed class PortfolioRiskTests
{
    private static BarSeries MakeSeries(string symbol, params double[] closes)
    {
        var bars = new List<Bar>();
        var start = new DateTime(2026, 1, 1);
        for (var i = 0; i < closes.Length; i++)
        {
            bars.Add(new Bar(start.AddDays(i), closes[i], closes[i], closes[i], closes[i], 1000d));
        }

        return new BarSeries { Symbol = symbol, Name = symbol, Bars = bars };
    }

    [Fact]
    public void Compute_WithFlatPrices_ShouldHaveZeroVolatilityAndDrawdown()
    {
        var series = MakeSeries("sh600000", 10, 10, 10, 10, 10, 10);
        var metrics = PortfolioRiskCalculator.Compute(new[] { (1000d, series) });

        Assert.NotNull(metrics);
        Assert.Equal(0d, metrics!.PeriodReturn, 6);
        Assert.Equal(0d, metrics.AnnualVolatility, 6);
        Assert.Equal(0d, metrics.MaxDrawdown, 6);
    }

    [Fact]
    public void Compute_WithMonotonicRise_ShouldHavePositiveReturnAndNoDrawdown()
    {
        var series = MakeSeries("sh600000", 10, 11, 12, 13, 14, 15);
        var metrics = PortfolioRiskCalculator.Compute(new[] { (100d, series) });

        Assert.NotNull(metrics);
        Assert.True(metrics!.PeriodReturn > 0.4);
        Assert.Equal(0d, metrics.MaxDrawdown, 6);
        Assert.True(metrics.AnnualReturn > metrics.PeriodReturn);
    }

    [Fact]
    public void Compute_WithDrawdown_ShouldDetectPeakToTrough()
    {
        // 10 → 20 → 10：峰值 20，谷底 10，最大回撤 -50%
        var series = MakeSeries("sh600000", 10, 15, 20, 15, 10, 10);
        var metrics = PortfolioRiskCalculator.Compute(new[] { (100d, series) });

        Assert.NotNull(metrics);
        Assert.Equal(-0.5d, metrics!.MaxDrawdown, 6);
    }

    [Fact]
    public void Compute_WithTwoHoldings_ShouldWeightByShares()
    {
        var a = MakeSeries("sh600000", 10, 15, 20);
        var b = MakeSeries("sh600001", 20, 20, 20);
        // 组合：100 股 A + 100 股 B → 3000 → 3500 → 4000，区间 +33.33%
        var metrics = PortfolioRiskCalculator.Compute(new[] { (100d, a), (100d, b) });

        Assert.NotNull(metrics);
        Assert.Equal(0.333333d, metrics!.PeriodReturn, 4);
    }

    [Fact]
    public void Compute_WithBenchmark_ShouldReturnBeta()
    {
        var series = MakeSeries("sh600000", 10, 11, 12, 13, 14, 15);
        var bench = MakeSeries("sh000300", 100, 110, 120, 130, 140, 150);
        var metrics = PortfolioRiskCalculator.Compute(new[] { (100d, series) }, bench);

        Assert.NotNull(metrics);
        Assert.True(metrics!.Beta > 0.9 && metrics.Beta < 1.1);
        Assert.True(metrics.Correlation > 0.99);
    }

    [Fact]
    public void Compute_WithoutHoldings_ShouldReturnNull()
    {
        Assert.Null(PortfolioRiskCalculator.Compute(Array.Empty<(double, BarSeries)>()));
    }
}