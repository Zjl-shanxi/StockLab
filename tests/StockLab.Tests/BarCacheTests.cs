using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using StockLab.Core.Models;
using StockLab.Core.Storage;
using Xunit;

namespace StockLab.Tests;

/// <summary>本地 SQLite 日线缓存：写入、读回、幂等更新、统计。</summary>
public sealed class BarCacheTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "stocklab-cache-" + Guid.NewGuid().ToString("N"));

    private static List<Bar> Series(double start, int count, DateTime from)
    {
        var list = new List<Bar>();
        for (var i = 0; i < count; i++)
        {
            var price = start + i;
            list.Add(new Bar(from.AddDays(i), price, price + 1, price - 1, price, 1000 + i));
        }

        return list;
    }

    [Fact]
    public void SaveThenLoad_ShouldRoundTrip()
    {
        using var cache = new BarCache(_dir);
        Assert.True(cache.Enabled);

        var from = new DateTime(2026, 11, 2);
        var bars = Series(10, 5, from);
        var written = cache.Save("sh600519", bars);

        Assert.Equal(5, written);

        var loaded = cache.Load("sh600519");
        Assert.Equal(5, loaded.Count);
        Assert.Equal(10, loaded[0].Close, 3);
        Assert.Equal(14, loaded[^1].Close, 3);
        Assert.Equal(bars[2].High, loaded[2].High, 3);
        Assert.Equal(from, loaded[0].Date.Date);
    }

    [Fact]
    public void SaveTwice_ShouldUpsertNotDuplicate()
    {
        using var cache = new BarCache(_dir);
        var from = new DateTime(2026, 11, 2);

        cache.Save("sh600519", Series(10, 3, from));

        // 同一批日期重新写入（价格变化）→ 覆盖，总条数不变
        var updated = Series(20, 3, from);
        cache.Save("sh600519", updated);

        var loaded = cache.Load("sh600519");
        Assert.Equal(3, loaded.Count);
        Assert.Equal(20, loaded[0].Close, 3);
    }

    [Fact]
    public void LastDate_ShouldReflectLatestBar()
    {
        using var cache = new BarCache(_dir);
        var from = new DateTime(2026, 11, 2);
        cache.Save("sh600519", Series(10, 4, from));

        Assert.Equal(from.AddDays(3), cache.LastDate("sh600519"));
        Assert.Null(cache.LastDate("sz000001"));
    }

    [Fact]
    public void Stats_ShouldCountSymbolsAndBars()
    {
        using var cache = new BarCache(_dir);
        var from = new DateTime(2026, 11, 2);
        cache.Save("sh600519", Series(10, 3, from));
        cache.Save("sz300750", Series(200, 4, from));

        var stats = cache.GetStats();
        Assert.Equal(2, stats.Symbols);
        Assert.Equal(7, stats.Bars);
        Assert.Contains("2 只", stats.Describe());
        Assert.True(stats.Newest >= from.AddDays(3));
    }

    [Fact]
    public void Clear_ShouldRemoveAllBars()
    {
        using var cache = new BarCache(_dir);
        cache.Save("sh600519", Series(10, 3, new DateTime(2026, 11, 2)));
        cache.Clear();

        Assert.Empty(cache.Load("sh600519"));
        Assert.Equal(0, cache.GetStats().Bars);
    }

    [Fact]
    public void DisabledCache_ShouldBehaveAsNoOp()
    {
        using var cache = new BarCache(null);
        Assert.False(cache.Enabled);
        Assert.Empty(cache.Load("sh600519"));
        Assert.Equal(0, cache.Save("sh600519", Series(10, 3, new DateTime(2026, 11, 2))));
        Assert.Null(cache.LastDate("sh600519"));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_dir))
            {
                Directory.Delete(_dir, recursive: true);
            }
        }
        catch
        {
            // 测试清理失败不影响结论
        }
    }
}
