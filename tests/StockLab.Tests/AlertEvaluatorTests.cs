using System;
using System.Collections.Generic;
using System.Linq;
using StockLab.Core.Models;
using StockLab.Core.Services;
using Xunit;

namespace StockLab.Tests;

/// <summary>提醒求值：价格 / 偏离率 / 异动线，含冷却。</summary>
public sealed class AlertEvaluatorTests
{
    private static readonly DateTime Now = new(2026, 12, 4, 10, 30, 0);

    private static AlertRule Rule(AlertKind kind, double threshold, int ma = 20) => new()
    {
        Symbol = "sh600519",
        Name = "贵州茅台",
        Kind = kind,
        Threshold = threshold,
        MaPeriod = ma,
    };

    private static Dictionary<string, double> Quote(double price) =>
        new(StringComparer.OrdinalIgnoreCase) { ["sh600519"] = price };

    [Fact]
    public void PriceAbove_ShouldHitOnlyWhenCrossed()
    {
        var rule = Rule(AlertKind.PriceAbove, 1500);

        Assert.Empty(AlertEvaluator.Evaluate(new[] { rule }, Quote(1499), null, null, Now));

        var hits = AlertEvaluator.Evaluate(new[] { rule }, Quote(1501), null, null, Now);
        Assert.Single(hits);
        Assert.Contains("1501", hits[0].Message);
    }

    [Fact]
    public void PriceBelow_ShouldHitOnlyWhenCrossed()
    {
        var rule = Rule(AlertKind.PriceBelow, 1400);

        Assert.Empty(AlertEvaluator.Evaluate(new[] { rule }, Quote(1401), null, null, Now));
        Assert.Single(AlertEvaluator.Evaluate(new[] { rule }, Quote(1399), null, null, Now));
    }

    [Fact]
    public void Deviation_ShouldTriggerBothDirections()
    {
        var rule = Rule(AlertKind.Deviation, 5);
        var ma = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase) { ["sh600519"] = 100 };

        // +6% → 触发
        Assert.Single(AlertEvaluator.Evaluate(new[] { rule }, Quote(106), ma, null, Now));

        rule.LastTriggeredAt = null;
        // −6% → 也触发
        Assert.Single(AlertEvaluator.Evaluate(new[] { rule }, Quote(94), ma, null, Now));

        rule.LastTriggeredAt = null;
        // +3% → 不触发
        Assert.Empty(AlertEvaluator.Evaluate(new[] { rule }, Quote(103), ma, null, Now));
    }

    [Fact]
    public void AbnormalLine_ShouldHitAtOrAboveLine()
    {
        var rule = Rule(AlertKind.AbnormalLine, 0);
        var line = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase) { ["sh600519"] = 3000 };

        Assert.Empty(AlertEvaluator.Evaluate(new[] { rule }, Quote(2999), null, line, Now));
        Assert.Single(AlertEvaluator.Evaluate(new[] { rule }, Quote(3000), null, line, Now));
    }

    [Fact]
    public void Cooldown_ShouldSuppressRepeatWithinWindow()
    {
        var rule = Rule(AlertKind.PriceAbove, 1500);

        Assert.Single(AlertEvaluator.Evaluate(new[] { rule }, Quote(1501), null, null, Now));
        // 同一规则 1 分钟后不再提醒
        Assert.Empty(AlertEvaluator.Evaluate(new[] { rule }, Quote(1502), null, null, Now.AddMinutes(1)));
        // 超过冷却时间后可以再次提醒
        Assert.Single(AlertEvaluator.Evaluate(new[] { rule }, Quote(1503), null, null, Now.AddMinutes(10)));
    }

    [Fact]
    public void DisabledRule_ShouldBeIgnored()
    {
        var rule = Rule(AlertKind.PriceAbove, 100);
        rule.Enabled = false;

        Assert.Empty(AlertEvaluator.Evaluate(new[] { rule }, Quote(200), null, null, Now));
    }
}
