using System;
using System.Collections.Generic;
using System.Linq;
using StockLab.Core.Models;
using StockLab.Core.Services;
using Xunit;

namespace StockLab.Tests;

/// <summary>K 线数据补齐：当日量柱必须出现，且只补一次。</summary>
public sealed class ChartDataTests
{
    private static BarSeries MakeSeries()
    {
        var start = new DateTime(2026, 11, 25);
        var bars = new List<Bar>();
        for (var i = 0; i < 5; i++)
        {
            bars.Add(new Bar(start.AddDays(i), 10 + i, 11 + i, 9 + i, 10.5 + i, 1000 + i));
        }

        return new BarSeries { Symbol = "sh600519", Name = "贵州茅台", Bars = bars };
    }

    [Fact]
    public void AppendToday_ShouldAddOneBarWithVolume()
    {
        var series = MakeSeries();
        var quote = new RealtimeQuote
        {
            Symbol = "sh600519",
            Price = 16.5,
            Open = 15.8,
            High = 16.9,
            Low = 15.5,
            Volume = 8888,
            Time = new DateTime(2026, 12, 2, 15, 20, 0),
        };

        var result = BarMerger.AppendQuoteBarIfMissing(series, quote);

        Assert.Equal(6, result.Bars.Count);
        Assert.Equal(new DateTime(2026, 12, 2), result.Bars[^1].Date);
        Assert.Equal(8888, result.Bars[^1].Volume);

        // 幂等：同一天再补一次不会变长
        var again = BarMerger.AppendQuoteBarIfMissing(result, quote);
        Assert.Equal(6, again.Bars.Count);
    }

    [Fact]
    public void AppendToday_WhenLastBarIsToday_ShouldNotDuplicate()
    {
        var series = MakeSeries();
        var quote = new RealtimeQuote
        {
            Symbol = "sh600519",
            Price = 16.5,
            Volume = 8888,
            Time = new DateTime(2026, 11, 29, 15, 0, 0),
        };

        var result = BarMerger.AppendQuoteBarIfMissing(series, quote);
        Assert.Equal(series.Bars.Count, result.Bars.Count);
    }
}
