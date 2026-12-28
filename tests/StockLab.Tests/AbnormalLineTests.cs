using System;
using System.Collections.Generic;
using StockLab.Core.Models;
using StockLab.Core.Services;
using Xunit;

namespace StockLab.Tests;

/// <summary>异动线：移动窗口口径（10 日 / 30 日），不是从今天往后累加。</summary>
public sealed class AbnormalLineTests
{
    private static BarSeries FlatSeries(double close, int count = 40)
    {
        var bars = new List<Bar>();
        var start = new DateTime(2026, 10, 1);
        for (var i = 0; i < count; i++)
        {
            bars.Add(new Bar(start.AddDays(i), close, close, close, close, 1000));
        }

        return new BarSeries { Symbol = "sh600519", Name = "测试", Bars = bars };
    }

    [Fact]
    public void TodayLine_ShouldUseCloseFromTenDaysAgo()
    {
        var series = FlatSeries(10d);
        var rows = AbnormalLineAnalyzer.Analyze(series.Bars, 10d, "sh600519", 10, series.Bars[^1].Date);

        // 10 个交易日前的收盘也是 10 → 异动线 = 10 × 2 = 20（+100%）
        Assert.Equal(20d, rows[0].Line10, 2);
        // 现价 10 → 还需 100%
        Assert.Equal(100d, rows[0].Need10Percent, 1);
    }

    [Fact]
    public void MovingWindow_ShouldUseDifferentBaseEachDay()
    {
        // 构造递增收盘：base 每天都不同 → 异动线应逐日变化
        var bars = new List<Bar>();
        var start = new DateTime(2026, 10, 1);
        for (var i = 0; i < 40; i++)
        {
            bars.Add(new Bar(start.AddDays(i), 10 + i, 10 + i, 10 + i, 10 + i, 1000));
        }

        var series = new BarSeries { Symbol = "sh600519", Name = "递增", Bars = bars };
        var rows = AbnormalLineAnalyzer.Analyze(series.Bars, 50d, "sh600519", 10, bars[^1].Date);

        // 每天窗口前移一根 → 基准收盘 +1 → 异动线 +2
        Assert.NotEqual(rows[0].Line10, rows[1].Line10);
        Assert.Equal(rows[1].Line10 - rows[0].Line10, 2d, 2);
    }

    [Fact]
    public void GrowthBoard_ShouldUse150And300()
    {
        var series = FlatSeries(10d);
        var rows = AbnormalLineAnalyzer.Analyze(series.Bars, 10d, "sz300750", 10, series.Bars[^1].Date);

        Assert.Equal(25d, rows[0].Line10, 2);       // 10 × 2.5
        Assert.Equal(40d, rows[0].Line30, 2);       // 10 × 4
    }

    [Fact]
    public void Thresholds_ShouldMatchBoard()
    {
        var main = AbnormalLineAnalyzer.Thresholds("sh600519");
        Assert.Equal(100d, main.Short, 3);
        Assert.Equal(200d, main.Long, 3);

        var growth = AbnormalLineAnalyzer.Thresholds("sz300750");
        Assert.Equal(150d, growth.Short, 3);
        Assert.Equal(300d, growth.Long, 3);
    }

    [Fact]
    public void Space_FlatSeries_ShouldUseLowerRulePriceAndPickEarliestMax()
    {
        var series = FlatSeries(10d, 40);
        var result = AbnormalLineAnalyzer.AnalyzeSpace(series.Bars, 10d, "sh600519");

        // 10 日规则价 = 10×2 = 20，30 日规则价 = 10×3 = 30，先触发 10 日线。
        Assert.Equal(10, result.Days.Count);
        Assert.Equal(20d, result.Days[0].RulePrice, 2);
        Assert.Equal(20d, result.Days[^1].RulePrice, 2);
        Assert.Equal(10d, result.MaxSpacePoints, 2);
        Assert.Equal(100d, result.MaxSpacePercent, 2);
        Assert.Equal(1, result.MaxDay);
        Assert.False(result.IsNowHit);
    }

    [Fact]
    public void Space_RisingSeries_ShouldUse30DayCeilingWhenItIsLower()
    {
        var bars = new List<Bar>();
        var start = new DateTime(2026, 10, 1);
        for (var i = 0; i < 40; i++)
        {
            bars.Add(new Bar(start.AddDays(i), 10 + i, 10 + i, 10 + i, 10 + i, 1000));
        }

        var result = AbnormalLineAnalyzer.AnalyzeSpace(bars, 50d, "sh600519");
        var last = result.Days[^1];

        // T+10：10 日线 = 49×2 = 98；30 日线 = 29×3 = 87 → 30 日约束更低。
        Assert.Equal(87d, last.RulePrice, 2);
        Assert.Equal("30日+200%", last.RuleText);
        Assert.Equal(37d, last.SpacePoints, 2);
        Assert.Equal(10, result.MaxDay);
        Assert.Equal(37d, result.MaxSpacePoints, 2);
    }

    [Fact]
    public void Space_GrowthBoard_ShouldUse150And300()
    {
        var series = FlatSeries(10d, 40);
        var result = AbnormalLineAnalyzer.AnalyzeSpace(series.Bars, 10d, "sz300750");

        Assert.Equal(25d, result.Days[0].Line10, 2);
        Assert.Equal(40d, result.Days[0].Line30, 2);
        Assert.Equal(15d, result.MaxSpacePoints, 2);
        Assert.Equal(150d, result.MaxSpacePercent, 2);
    }

    [Fact]
    public void Space_WhenCurrentPriceAlreadyAboveTenDayRule_ShouldMarkHitButStillReportBestFutureCeiling()
    {
        var series = FlatSeries(10d, 40);
        var result = AbnormalLineAnalyzer.AnalyzeSpace(series.Bars, 35d, "sh600519");

        Assert.True(result.IsNowHit);
        Assert.Equal(0d, result.MaxSpacePoints, 2);
        Assert.True(result.HasMax);
    }
}
