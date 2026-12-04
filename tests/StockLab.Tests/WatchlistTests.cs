using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using StockLab.Core.Models;
using StockLab.Core.Storage;
using Xunit;

namespace StockLab.Tests;

/// <summary>自选股持久化（不计成本、记录加入价与时间）。</summary>
public sealed class WatchlistTests
{
    [Fact]
    public void WatchItems_ShouldRoundTripThroughStore()
    {
        var dir = Path.Combine(Path.GetTempPath(), "jaseq-watch-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);

        try
        {
            var store = new SettingsStore(dir);
            var settings = new AppSettings();
            settings.WatchItems = new List<WatchItem>
            {
                new() { Symbol = "sh600519", Name = "贵州茅台", AddedAt = new DateTime(2026, 12, 2, 10, 30, 0), AddedPrice = 1480.5 },
                new() { Symbol = "sz300750", Name = "宁德时代", AddedAt = new DateTime(2026, 12, 2, 11, 0, 0), AddedPrice = 210.0 },
            };

            Assert.True(store.Save(settings));
            var loaded = store.Load();

            Assert.Equal(2, loaded.WatchItems.Count);
            var first = loaded.WatchItems.Single(w => w.Symbol == "sh600519");
            Assert.Equal("贵州茅台", first.Name);
            Assert.Equal(1480.5, first.AddedPrice, 3);
            Assert.Equal(10, first.AddedAt.Hour);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void WatchItems_ShouldNotAffectPortfolio()
    {
        var settings = new AppSettings();
        settings.WatchItems.Add(new WatchItem { Symbol = "sh600519", AddedPrice = 100 });

        Assert.Empty(settings.Portfolio.Holdings);
    }
}
