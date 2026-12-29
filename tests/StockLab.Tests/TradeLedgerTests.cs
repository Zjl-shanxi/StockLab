using System;
using System.Collections.Generic;
using StockLab.Core.Models;
using StockLab.Core.Services;
using Xunit;

namespace StockLab.Tests;

/// <summary>成交账本：移动加权成本与已实现盈亏。</summary>
public sealed class TradeLedgerTests
{
    private static TradeEntry Buy(double price, double shares, double fee = 0, int day = 1) => new()
    {
        Symbol = "sh600519",
        Name = "贵州茅台",
        Side = TradeSide.Buy,
        Price = price,
        Shares = shares,
        Fee = fee,
        Date = new DateTime(2026, 12, day),
    };

    private static TradeEntry Sell(double price, double shares, double fee = 0, int day = 2) => new()
    {
        Symbol = "sh600519",
        Name = "贵州茅台",
        Side = TradeSide.Sell,
        Price = price,
        Shares = shares,
        Fee = fee,
        Date = new DateTime(2026, 12, day),
    };

    [Fact]
    public void BuyOnly_ShouldComputeWeightedCost()
    {
        var summary = TradeLedger.Settle(new[] { Buy(10, 1000), Buy(12, 1000) });

        var position = summary.Positions[0];
        Assert.Equal(2000, position.Shares, 2);
        Assert.Equal(11, position.Cost, 4);      // (10×1000 + 12×1000) / 2000
        Assert.Equal(0, position.RealizedProfit, 2);
    }

    [Fact]
    public void Sell_ShouldRealizeProfitAgainstWeightedCost()
    {
        var summary = TradeLedger.Settle(new[]
        {
            Buy(10, 1000),
            Sell(13, 500),
        });

        var position = summary.Positions[0];
        Assert.Equal(500, position.Shares, 2);
        Assert.Equal(10, position.Cost, 4);       // 卖出不改变成本价
        Assert.Equal(1500, position.RealizedProfit, 2);   // (13 − 10) × 500
    }

    [Fact]
    public void Fee_ShouldReduceRealizedProfitAndRaiseCost()
    {
        var summary = TradeLedger.Settle(new[]
        {
            Buy(10, 1000, fee: 20),
            Sell(11, 1000, fee: 15),
        });

        var position = summary.Positions[0];
        Assert.Equal(10.02, position.Cost, 4);            // (10×1000 + 20)/1000
        Assert.Equal(965, position.RealizedProfit, 2);    // (11 − 10.02)×1000 − 15
        Assert.Equal(35, position.Fee, 2);
    }

    [Fact]
    public void SellMoreThanHeld_ShouldNotGoNegative()
    {
        var summary = TradeLedger.Settle(new[]
        {
            Buy(10, 100),
            Sell(12, 200),
        });

        var position = summary.Positions[0];
        Assert.Equal(0, position.Shares, 2);
        Assert.Equal(200, position.RealizedProfit, 2);    // 只按 100 股结算
    }

    [Fact]
    public void Summary_ShouldAggregateRealizedAndWinRate()
    {
        var entries = new List<TradeEntry>
        {
            Buy(10, 1000),
            Sell(13, 500),
            new()
            {
                Symbol = "sz300750", Name = "宁德时代", Side = TradeSide.Buy,
                Price = 200, Shares = 100, Date = new DateTime(2026, 12, 1),
            },
            new()
            {
                Symbol = "sz300750", Name = "宁德时代", Side = TradeSide.Sell,
                Price = 190, Shares = 100, Date = new DateTime(2026, 12, 3),
            },
        };

        var summary = TradeLedger.Settle(entries);

        Assert.Equal(1500 + (-1000), summary.RealizedProfit, 2);
        Assert.Equal(0.5, summary.WinRate, 2);   // 一赚一亏
        Assert.Equal(4, summary.Count);
    }

    [Fact]
    public void SameDayTrades_ShouldKeepEntryOrderNotSortByRandomId()
    {
        // 同一天先买后卖；显式使用和进入顺序相反的 Id，确保不再按随机 Guid 排成「先卖后买」。
        var buy = Buy(10, 100, day: 5);
        var sell = Sell(12, 100, day: 5);
        buy.Id = "z-first-buy";
        sell.Id = "a-second-sell";

        var summary = TradeLedger.Settle(new[] { buy, sell });

        var position = summary.Positions[0];
        Assert.Equal(0, position.Shares, 2);
        Assert.Equal(200, position.RealizedProfit, 2);
        Assert.Equal(2, position.Count);
    }
}
