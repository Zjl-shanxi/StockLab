using System;
using System.Linq;
using StockLab.Core.Services;
using Xunit;

namespace StockLab.Tests;

/// <summary>涨停价与异动阈值推演。</summary>
public sealed class LimitUpTests
{
    [Theory]
    [InlineData("600519", "贵州茅台", "主板", 10d)]
    [InlineData("300750", "宁德时代", "创业板", 20d)]
    [InlineData("688981", "中芯国际", "科创板", 20d)]
    [InlineData("830799", "北交所股", "北交所", 30d)]
    public void Resolve_ShouldMatchBoardRules(string symbol, string name, string board, double limit)
    {
        var (actualBoard, actualLimit, _) = LimitUpAnalyzer.Resolve(symbol, name);
        Assert.Equal(board, actualBoard);
        Assert.Equal(limit, actualLimit, 3);
    }

    [Fact]
    public void Resolve_MainBoardSt_ShouldUseFivePercent()
    {
        var (_, limit, isSt) = LimitUpAnalyzer.Resolve("600123", "ST某某");
        Assert.True(isSt);
        Assert.Equal(5d, limit, 3);
    }

    [Fact]
    public void Resolve_GrowthBoardSt_ShouldKeepTwentyPercent()
    {
        var (_, limit, isSt) = LimitUpAnalyzer.Resolve("300123", "ST创业");
        Assert.True(isSt);
        Assert.Equal(20d, limit, 3);
    }

    [Fact]
    public void LimitUpPrice_ShouldRoundToCent()
    {
        Assert.Equal(11.00, LimitUpAnalyzer.LimitUpPrice(10.00, 10), 2);
        Assert.Equal(9.00, LimitUpAnalyzer.LimitDownPrice(10.00, 10), 2);
        Assert.Equal(1471.83, LimitUpAnalyzer.LimitUpPrice(1338.03, 10), 2);
    }

    [Fact]
    public void Analyze_ShouldCompoundTenDays()
    {
        var analysis = LimitUpAnalyzer.Analyze("600519", "贵州茅台", 10d, 10, new DateTime(2026, 12, 4));

        Assert.Equal(11, analysis.Days.Count);   // T+0..T+10
        Assert.Equal(10.00, analysis.Days[0].Price, 2);   // T+0 就是基准价
        Assert.Equal(11.00, analysis.Days[1].Price, 2);

        // 10 个连板：1.1^10 - 1 ≈ 159.37%
        Assert.InRange(analysis.Days[^1].CumulativePercent, 150d, 170d);

        // 日期只落在工作日
        Assert.All(analysis.Days, d => Assert.False(d.Date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday));
    }

    [Fact]
    public void Analyze_ShouldExposeAbnormalThresholds()
    {
        var main = LimitUpAnalyzer.Analyze("600519", "贵州茅台", 10d);
        Assert.Equal(100d, main.AbnormalThresholdPercent, 3);
        Assert.Equal(200d, main.SevereThresholdPercent, 3);

        var growth = LimitUpAnalyzer.Analyze("300750", "宁德时代", 10d);
        Assert.Equal(150d, growth.AbnormalThresholdPercent, 3);
        Assert.Equal(300d, growth.SevereThresholdPercent, 3);
    }
}
