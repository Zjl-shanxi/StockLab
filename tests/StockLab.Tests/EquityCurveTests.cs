using System;
using System.Collections.Generic;
using System.Linq;
using StockLab.Core.Models;
using StockLab.Core.Services;
using Xunit;

namespace StockLab.Tests;

/// <summary>净值曲线：按成交还原持股、估值与复盘指标。</summary>
public sealed class EquityCurveTests
{
    private static List<Bar> Series(double start, double step, int count, DateTime from)
    {
        var list = new List<Bar>();
        var price = start;
        for (var i = 0; i < count; i++)
        {
            list.Add(new Bar(from.AddDays(i), price, price, price, price, 1000));
            price += step;
        }

        return list;
    }

    private static TradeEntry Buy(string symbol, double price, double shares, DateTime date) => new()
    {
        Symbol = symbol,
        Side = TradeSide.Buy,
        Price = price,
        Shares = shares,
        Date = date,
    };

    [Fact]
    public void SingleSymbol_ShouldFollowPriceAndNormalize()
    {
        var from = new DateTime(2026, 11, 2);
        var bars = Series(10, 1, 10, from);   // 10..19
        var trades = new[] { Buy("sh600519", 10, 1000, from) };

        var result = EquityCurve.Compute(
            trades,
            new Dictionary<string, IReadOnlyList<Bar>>(StringComparer.OrdinalIgnoreCase) { ["sh600519"] = bars });

        Assert.False(result.IsEmpty);
        Assert.Equal(1d, result.Points[0].Normalized, 4);      // 首日归一
        Assert.Equal(1.9d, result.Points[^1].Normalized, 4);   // 19 / 10
        Assert.Equal(0.9d, result.PeriodReturn, 4);
        Assert.Equal(0d, result.MaxDrawdown, 4);               // 单调上涨无回撤
        Assert.Equal(1d, result.WinRate, 4);                   // 每天上涨
    }

    [Fact]
    public void SellHalf_ShouldHalvePositionValue()
    {
        var from = new DateTime(2026, 11, 2);
        var bars = Series(10, 0, 10, from);   // 恒定 10
        var trades = new[]
        {
            Buy("sh600519", 10, 1000, from),
            new TradeEntry
            {
                Symbol = "sh600519", Side = TradeSide.Sell, Price = 10, Shares = 500,
                Date = from.AddDays(4),
            },
        };

        var result = EquityCurve.Compute(
            trades,
            new Dictionary<string, IReadOnlyList<Bar>>(StringComparer.OrdinalIgnoreCase) { ["sh600519"] = bars });

        // 同价卖出是等价转换（现金替代股票）→ 净值不应变化
        Assert.Equal(1d, result.Points[^1].Normalized, 4);
        Assert.Equal(0d, result.MaxDrawdown, 4);
    }

    [Fact]
    public void Drawdown_ShouldCapturePeakToTrough()
    {
        var from = new DateTime(2026, 11, 2);
        var prices = new[] { 10d, 20d, 10d, 10d };
        var bars = prices.Select((p, i) => new Bar(from.AddDays(i), p, p, p, p, 1000)).ToList();
        var trades = new[] { Buy("sh600519", 10, 1000, from) };

        var result = EquityCurve.Compute(
            trades,
            new Dictionary<string, IReadOnlyList<Bar>>(StringComparer.OrdinalIgnoreCase) { ["sh600519"] = bars });

        // 20 → 10 = −50%
        Assert.Equal(-0.5d, result.MaxDrawdown, 4);
    }

    [Fact]
    public void Benchmark_ShouldNormalizeFromSameStart()
    {
        var from = new DateTime(2026, 11, 2);
        var bars = Series(10, 1, 5, from);       // 10..14 → +40%
        var bench = Series(100, 0, 5, from);      // 恒定 100 → 0%
        var trades = new[] { Buy("sh600519", 10, 1000, from) };

        var result = EquityCurve.Compute(
            trades,
            new Dictionary<string, IReadOnlyList<Bar>>(StringComparer.OrdinalIgnoreCase) { ["sh600519"] = bars },
            bench);

        Assert.Equal(0.4d, result.PeriodReturn, 4);
        Assert.Equal(0d, result.BenchmarkReturn, 4);
        Assert.Equal(0.4d, result.ExcessReturn, 4);
    }

    [Fact]
    public void NoTrades_ShouldReturnEmpty()
    {
        var from = new DateTime(2026, 11, 2);
        var bars = Series(10, 1, 5, from);

        var result = EquityCurve.Compute(
            Array.Empty<TradeEntry>(),
            new Dictionary<string, IReadOnlyList<Bar>>(StringComparer.OrdinalIgnoreCase) { ["sh600519"] = bars });

        Assert.True(result.IsEmpty);
    }
}
