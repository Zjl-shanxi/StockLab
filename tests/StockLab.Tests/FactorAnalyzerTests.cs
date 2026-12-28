using StockLab.Core.Models;
using StockLab.Core.Services;
using Xunit;

namespace StockLab.Tests;

public sealed class FactorAnalyzerTests
{
    private static BarSeries Series(string symbol, double[] closes, double[]? volumes = null)
    {
        var start = new DateTime(2025, 1, 2);
        var bars = closes.Select((c, i) => new Bar(
            start.AddDays(i), c, c, c, c, volumes is null ? 1000 : volumes[i])).ToList();
        return new BarSeries { Symbol = symbol, Name = symbol, Bars = bars };
    }

    private static double[] ClosesFromReturns(double start, int count, Func<int, double> dailyReturn)
    {
        var closes = new double[count];
        closes[0] = start;
        for (var i = 1; i < count; i++)
        {
            closes[i] = closes[i - 1] * (1d + dailyReturn(i));
        }

        return closes;
    }

    [Fact]
    public void Momentum_RelativeStrength_Volatility_Atr_ShouldBeComputed()
    {
        var closes = Enumerable.Range(0, 130).Select(i => 100d + i).ToArray();
        var series = Series("sh600000", closes);
        var benchmark = Series("sh000300", Enumerable.Repeat(100d, 130).ToArray());

        var report = FactorAnalyzer.Compute(
            new[] { new FactorInput("sh600000", "测试股", 100, closes[^1], series) },
            benchmark);

        var row = Assert.Single(report.Rows);
        Assert.Equal(100d, row.Weight, 6);
        Assert.Equal((closes[^1] / closes[^21] - 1) * 100, row.Return20!.Value, 6);
        Assert.Equal((closes[^1] / closes[^61] - 1) * 100, row.Return60!.Value, 6);
        Assert.Equal((closes[^1] / closes[^121] - 1) * 100, row.Return120!.Value, 6);
        Assert.Equal(row.Return60!.Value, row.Rs60!.Value, 6);
        Assert.NotNull(row.Rs20);
        Assert.NotNull(row.Vol20);
        Assert.NotNull(row.Vol60);
        Assert.True(row.Vol60 > 0);
        Assert.Equal(1d, row.VolumeRatio!.Value, 6);
        Assert.Equal(0d, row.MaxDrawdown!.Value, 6);
        Assert.Equal("多头排列", row.TrendText);
        Assert.Equal(1d / closes[^1] * 100d, row.AtrPercent!.Value, 4);
        var annualized = (Math.Pow(1d + row.Return60.Value / 100d, 250d / 60d) - 1d) * 100d;
        Assert.Equal((annualized - 2d) / row.Vol60.Value, row.Sharpe60!.Value, 6);
        Assert.Null(row.Beta250);
        Assert.Null(row.CompositeScore);
        Assert.Equal(100d, row.RiskContribution!.Value, 4);
    }

    [Fact]
    public void RiskContribution_ShouldSumToOneHundred_AndFollowCovariance()
    {
        var a = ClosesFromReturns(1d, 61, i => i % 2 == 0 ? 0.02 : -0.02);
        var b = Enumerable.Range(0, 61).Select(i => Math.Pow(1.001, i)).ToArray();

        var sharesB = 50d * a[^1] / b[^1];
        var report = FactorAnalyzer.Compute(new[]
        {
            new FactorInput("sh600001", "A", 50, a[^1], Series("sh600001", a)),
            new FactorInput("sz000001", "B", sharesB, b[^1], Series("sz000001", b)),
        });

        Assert.Equal(2, report.Rows.Count);
        Assert.Equal(100d, report.Rows.Sum(r => r.RiskContribution!.Value), 4);
        var riskA = report.Rows.First(r => r.Name == "A").RiskContribution!.Value;
        Assert.True(riskA > 99d, $"riskA={riskA}");
        Assert.NotNull(report.Summary.PortfolioVolatility);
        Assert.Equal("A", report.Summary.TopRiskName);
        Assert.Equal(riskA, report.Summary.TopRiskContribution!.Value, 6);
        Assert.Equal(0.5d, report.Summary.Hhi, 6);
        Assert.Equal(2d, report.Summary.EffectiveCount, 6);
        Assert.Equal(50d, report.Summary.Top1Weight, 6);
        Assert.Equal(100d, report.Summary.Top5Weight, 6);
    }

    [Fact]
    public void CompositeScore_ShouldRankStrongerMomentumHigher()
    {
        var a = ClosesFromReturns(10d, 130, i => 0.003 + (i % 2 == 0 ? 0.006 : -0.006));
        var b = ClosesFromReturns(10d, 130, i => 0.0002 + (i % 2 == 0 ? 0.003 : -0.003));
        var c = ClosesFromReturns(10d, 130, i => -0.002 + (i % 2 == 0 ? 0.010 : -0.010));
        var benchmark = Series("sh000300", Enumerable.Repeat(100d, 130).ToArray());

        var report = FactorAnalyzer.Compute(new[]
        {
            new FactorInput("sh600001", "强", 100, a[^1], Series("sh600001", a)),
            new FactorInput("sh600002", "平", 100, b[^1], Series("sh600002", b)),
            new FactorInput("sh600003", "弱", 100, c[^1], Series("sh600003", c)),
        }, benchmark);

        var strong = report.Rows.First(r => r.Name == "强");
        var flat = report.Rows.First(r => r.Name == "平");
        var weak = report.Rows.First(r => r.Name == "弱");
        Assert.NotNull(strong.CompositeScore);
        Assert.NotNull(flat.CompositeScore);
        Assert.NotNull(weak.CompositeScore);
        Assert.True(strong.CompositeScore > flat.CompositeScore);
        Assert.True(flat.CompositeScore > weak.CompositeScore);
        Assert.InRange(strong.CompositeScore!.Value, 0d, 100d);
        Assert.True(strong.Return60 > flat.Return60);
        Assert.True(flat.Return60 > weak.Return60);
        Assert.True(strong.Rs60 > 0);
        Assert.True(weak.Rs60 < 0);
        Assert.Equal("多头排列", strong.TrendText);
        Assert.Equal("空头", weak.TrendText);
    }

    [Fact]
    public void Concentration_ShouldReportWeightsHhiAndWeightedBeta()
    {
        var dates = Enumerable.Range(0, 260).Select(i => new DateTime(2025, 1, 2).AddDays(i)).ToArray();
        var bench = dates.Select((d, i) => new Bar(d, 100, 100, 100, 100d + i * 0.05, 1000)).ToList();
        var benchmark = new BarSeries { Symbol = "sh000300", Name = "沪深300", Bars = bench };

        // 与基准同涨同跌的持仓：beta≈1
        var aCloses = bench.Select(b => b.Close).ToArray();
        var bCloses = bench.Select(b => b.Close).ToArray();
        var report = FactorAnalyzer.Compute(new[]
        {
            new FactorInput("sh600001", "大", 300, aCloses[^1], Series("sh600001", aCloses)),
            new FactorInput("sh600002", "小", 100, bCloses[^1], Series("sh600002", bCloses)),
        }, benchmark);

        Assert.Equal(75d, report.Summary.Top1Weight, 4);
        Assert.Equal(100d, report.Summary.Top5Weight, 4);
        Assert.Equal(0.75 * 0.75 + 0.25 * 0.25, report.Summary.Hhi, 6);
        Assert.Equal(1d / (0.75 * 0.75 + 0.25 * 0.25), report.Summary.EffectiveCount, 6);
        Assert.Equal(1d, report.Rows[0].Beta250!.Value, 3);
        Assert.Equal(1d, report.Rows[0].Correlation250!.Value, 3);
        Assert.Equal(1d, report.Summary.WeightedBeta!.Value, 3);
        Assert.NotNull(report.Rows[0].MaxDrawdown);
        Assert.Equal(0d, report.Rows[0].MaxDrawdown!.Value, 4);
    }

    [Fact]
    public void ShortOrMissingData_ShouldDegradeGracefully()
    {
        Assert.Empty(FactorAnalyzer.Compute(null).Rows);
        Assert.Empty(FactorAnalyzer.Compute(Array.Empty<FactorInput>()).Rows);

        var shortSeries = Series("sh600000", new[] { 10d, 11d, 12d });
        var report = FactorAnalyzer.Compute(
            new[] { new FactorInput("sh600000", "短", 100, 12, shortSeries) });
        var row = Assert.Single(report.Rows);
        Assert.Null(row.Return20);
        Assert.Null(row.Vol20);
        Assert.Null(row.TrendScore);
        Assert.Equal("—", row.TrendText);
        Assert.Null(row.Sharpe60);
        Assert.Null(row.Beta250);
        Assert.Null(row.RiskContribution);
        Assert.Null(row.CompositeScore);
    }

    [Fact]
    public void Macd_Rsi_Adx_ShouldUseStandardPeriods()
    {
        var start = new DateTime(2025, 1, 2);
        var bars = new List<Bar>();
        for (var i = 0; i < 90; i++)
        {
            var close = 100d + i;
            bars.Add(new Bar(start.AddDays(i), close, close + 1d, close - 1d, close, 1000));
        }

        var series = new BarSeries { Symbol = "sh600000", Name = "测试", Bars = bars };
        var report = FactorAnalyzer.Compute(
            new[] { new FactorInput("sh600000", "测试", 100, 189, series) });
        var row = Assert.Single(report.Rows);

        Assert.NotNull(row.MacdDif);
        Assert.NotNull(row.MacdDea);
        Assert.NotNull(row.MacdHistogram);
        Assert.True(row.MacdDif > 0);
        Assert.Equal(2d * (row.MacdDif.Value - row.MacdDea.Value), row.MacdHistogram!.Value, 6);
        Assert.Equal(100d, row.Rsi14!.Value, 3);
        Assert.NotNull(row.Adx14);
        Assert.InRange(row.Adx14!.Value, 90d, 100d);

        // 单调下跌 → RSI 为 0
        var falling = Enumerable.Range(0, 30).Select(i => 200d - i).ToArray();
        var fallingReport = FactorAnalyzer.Compute(
            new[] { new FactorInput("sh600001", "下跌", 100, falling[^1], Series("sh600001", falling)) });
        Assert.Equal(0d, fallingReport.Rows[0].Rsi14!.Value, 3);

        // 数据不足 → 指标为 null 而不是 0 或异常值
        var shortReport = FactorAnalyzer.Compute(
            new[] { new FactorInput("sh600002", "短", 100, 3, Series("sh600002", new[] { 1d, 2d, 3d })) });
        Assert.Null(shortReport.Rows[0].MacdHistogram);
        Assert.Null(shortReport.Rows[0].Rsi14);
        Assert.Null(shortReport.Rows[0].Adx14);
    }
}
