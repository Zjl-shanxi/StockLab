using System;
using System.Linq;
using StockLab.Core.Services;
using Xunit;

namespace StockLab.Tests;

/// <summary>异动推演：第几日触发 10日100% / 30日200%，以及当日最大安全涨幅。</summary>
public sealed class AbnormalTests
{
    [Fact]
    public void ContinuousLimitUp_ShouldTrigger10Day100OnDay8()
    {
        // 主板 10%：1.1^n ≥ 2 → n = 8（1.1^8 ≈ 2.14）
        var analysis = LimitUpAnalyzer.Analyze("600519", "贵州茅台", 10d, 30, new DateTime(2026, 12, 4), 10d);

        var day8 = analysis.Days.Single(d => d.Day == 8);
        Assert.True(day8.IsTrigger);
        Assert.Equal("10日100%", day8.RuleText);

        var day7 = analysis.Days.Single(d => d.Day == 7);
        Assert.False(day7.IsTrigger);
        Assert.True(day7.RemainingPercent > 0);
    }

    [Fact]
    public void ContinuousLimitUp_ShouldTrigger30Day200Later()
    {
        // 1.1^n ≥ 3 → n = 12
        var analysis = LimitUpAnalyzer.Analyze("600519", "贵州茅台", 10d, 30, new DateTime(2026, 12, 4), 10d);

        var triggered = analysis.Days.Where(d => d.IsTrigger).Select(d => d.Day).ToList();
        Assert.Contains(8, triggered);
        Assert.Contains(12, triggered);
    }

    [Fact]
    public void MaxSafeGain_ShouldShrinkAsPriceApproachesThreshold()
    {
        var analysis = LimitUpAnalyzer.Analyze("600519", "贵州茅台", 10d, 10, new DateTime(2026, 12, 4), 10d);

        var day7 = analysis.Days.Single(d => d.Day == 7);
        var day8 = analysis.Days.Single(d => d.Day == 8);

        // 越接近 100% 阈值，当天能涨的「安全幅度」越小
        Assert.True(day8.MaxSafeGainPercent < day7.MaxSafeGainPercent);
        Assert.True(day8.MaxSafeGainPercent < 10d);
    }

    [Fact]
    public void GrowthBoard_ShouldUse150Rule()
    {
        var analysis = LimitUpAnalyzer.Analyze("300750", "宁德时代", 10d, 10, new DateTime(2026, 12, 4), 10d);
        Assert.Equal(150d, analysis.AbnormalThresholdPercent, 3);
        Assert.Equal(300d, analysis.SevereThresholdPercent, 3);
    }
}
