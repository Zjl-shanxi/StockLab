using System;
using System.Collections.Generic;
using System.Linq;
using StockLab.Core.Data.Sectors;
using StockLab.Core.Models;
using Xunit;

namespace StockLab.Tests;

public sealed class SectorAnalysisTests
{
    [Fact]
    public void ParseBoardList_ShouldMapEastmoneyFields()
    {
        const string json = "{\"rc\":0,\"data\":{\"total\":576,\"diff\":[{\"f2\":1214.47,\"f3\":7.76,\"f6\":123456789.0,\"f8\":7.96,\"f12\":\"BK1075\",\"f14\":\"电子身份证\",\"f20\":320515552000,\"f24\":16.09,\"f25\":-9.91,\"f62\":1270199008.0,\"f104\":38,\"f105\":0,\"f106\":0,\"f128\":\"京北方\",\"f136\":9.98,\"f140\":\"002987\",\"f141\":0}]}}";
        var (items, total) = SectorAnalysisService.ParseBoardList(json, concept: true);

        Assert.Equal(576, total);
        var board = Assert.Single(items);
        Assert.Equal("BK1075", board.Code);
        Assert.Equal("电子身份证", board.Name);
        Assert.True(board.IsConcept);
        Assert.Equal(7.76, board.ChangePercent, 2);
        Assert.Equal(16.09, board.Change60d, 2);
        Assert.Equal(-9.91, board.ChangeYtd, 2);
        Assert.Equal(38, board.UpCount);
        Assert.Equal("京北方", board.LeaderName);
        Assert.Equal(1.0, board.UpRatio, 2);
        Assert.InRange(SectorAnalysisCalculator.QuickScore(board), 0d, 100d);
    }

    [Fact]
    public void ParseBoardList_ShouldIgnoreMalformedRows()
    {
        const string json = "{\"rc\":0,\"data\":{\"total\":2,\"diff\":[{\"f3\":1.2,\"f12\":\"BK1\",\"f14\":\"有效\"},{\"f3\":1.2,\"f12\":\"\",\"f14\":\"坏行\"}]}}";
        var (items, _) = SectorAnalysisService.ParseBoardList(json, concept: false);
        Assert.Single(items);
        Assert.Equal("BK1", items[0].Code);
    }

    [Fact]
    public void ParseBars_ShouldParseKlineLines()
    {
        const string json = "{\"rc\":0,\"data\":{\"klines\":[\"2026-12-29,1948.77,1959.79,2000.38,1932.86,22072854,127682631477.00,3.48,1.03,20.04,2.19\",\"2026-12-30,1944.13,1915.93,1955.19,1888.46,24378703,127618509660.00,3.40,-2.24,-43.86,2.41\"]}}";
        var bars = SectorAnalysisService.ParseBars(json);
        Assert.Equal(2, bars.Count);
        Assert.Equal(new DateOnly(2026, 12, 30), bars[1].Date);
        Assert.Equal(1915.93, bars[1].Close, 2);
        Assert.Equal(127618509660.00, bars[1].Amount, 0);
        Assert.Equal(-2.24, bars[1].ChangePercent, 2);
        Assert.Equal(2.41, bars[1].TurnoverRate, 2);
    }

    [Fact]
    public void ParseLeaders_ShouldParseConstituentFields()
    {
        const string json = "{\"rc\":0,\"data\":{\"diff\":[{\"f2\":12.5,\"f3\":9.98,\"f6\":500000000,\"f8\":8.2,\"f12\":\"002987\",\"f14\":\"京北方\",\"f20\":20000000000,\"f24\":65.5,\"f25\":30.1,\"f62\":123000000}]}}";
        var leaders = SectorAnalysisService.ParseLeaders(json);
        var leader = Assert.Single(leaders);
        Assert.Equal("京北方", leader.Name);
        Assert.Equal(65.5, leader.Change60d, 2);
        Assert.Equal(9.98, leader.ChangePercent, 2);
    }

    [Fact]
    public void Compute_Uptrend_ShouldScoreHighAndFlagMainUptrend()
    {
        var end = new DateOnly(2026, 12, 31);
        var bars = MakeBars(80, end, i => 100d * Math.Pow(1.005d, i));
        var benchmark = MakeBars(80, end, _ => 100d);
        var board = CreateBoard();

        var metrics = SectorAnalysisCalculator.Compute(board, bars, benchmark);

        Assert.InRange(metrics.Return60d, 0.20d, 0.60d);
        Assert.True(metrics.Close > metrics.Ma20);
        Assert.True(metrics.Ma20 > metrics.Ma60);
        Assert.Equal("主升趋势", metrics.Stage);
        Assert.Equal("hot", metrics.StageTone);
        Assert.InRange(metrics.Score.Total, 60d, 100d);
        Assert.InRange(metrics.Score.Momentum, 40d, 100d);
        Assert.True(metrics.Sparkline.Count >= 60);
        Assert.True(metrics.Best20Return > 0.05d);
    }

    [Fact]
    public void Compute_Downtrend_ShouldFlagWeakAndScoreLow()
    {
        var end = new DateOnly(2026, 12, 31);
        var bars = MakeBars(80, end, i => 100d * Math.Pow(0.996d, i));
        var benchmark = MakeBars(80, end, _ => 100d);
        var board = CreateBoard();
        board.MainNetInflow = -50_000_000;
        board.UpCount = 5;
        board.DownCount = 45;
        board.TurnoverRate = 1.2;

        var metrics = SectorAnalysisCalculator.Compute(board, bars, benchmark);

        Assert.True(metrics.Return60d < -0.10d);
        Assert.True(metrics.Close < metrics.Ma20);
        Assert.Equal("弱势下行", metrics.Stage);
        Assert.True(metrics.Score.Total < 45d);
        Assert.True(metrics.ExcessReturn60d < 0d);
        Assert.True(metrics.MaxDrawdown < -0.15d);
    }

    [Fact]
    public void Compute_RallyThenPullback_ShouldMeasureBest20AndDrawdown()
    {
        var end = new DateOnly(2026, 12, 31);
        var bars = MakeBars(80, end, i =>
        {
            if (i < 35) return 100d;
            if (i < 55) return 100d * Math.Pow(1.02d, i - 34);
            return 100d * Math.Pow(1.02d, 20) * Math.Pow(0.985d, i - 54);
        });
        var benchmark = MakeBars(80, end, _ => 100d);

        var metrics = SectorAnalysisCalculator.Compute(CreateBoard(), bars, benchmark);

        Assert.True(metrics.Best20Return > 0.30d);
        Assert.True(metrics.MaxDrawdown < -0.05d);
        Assert.True(metrics.Best20Start < metrics.Best20End);
        Assert.True(metrics.HighDate >= metrics.RangeStart);
    }

    [Fact]
    public void QuickScore_ShouldFavorStrongerMomentumAndBreadth()
    {
        var strong = CreateBoard();
        strong.Change60d = 40d;
        strong.ChangePercent = 4d;
        strong.ChangeYtd = 60d;
        strong.UpCount = 45;
        strong.DownCount = 5;
        var weak = CreateBoard();
        weak.Change60d = -15d;
        weak.ChangePercent = -3d;
        weak.ChangeYtd = -20d;
        weak.UpCount = 5;
        weak.DownCount = 45;
        Assert.True(SectorAnalysisCalculator.QuickScore(strong) > SectorAnalysisCalculator.QuickScore(weak) + 20d);
    }

    [Fact]
    public void QuickScore_ShouldNotDependOnUnreliableSixtyDayListFields()
    {
        // 东方财富测试节点的 f24/f25 与板块日线不一致；速览分只能使用当日字段，避免把错误的中期涨幅当成强度。
        var a = CreateBoard();
        var b = CreateBoard();
        b.Change60d = 88d;
        b.ChangeYtd = -66d;
        Assert.Equal(SectorAnalysisCalculator.QuickScore(a), SectorAnalysisCalculator.QuickScore(b), 6);
    }

    private static SectorBoardInfo CreateBoard() => new()
    {
        Code = "BK0001",
        Name = "测试板块",
        IsConcept = true,
        Price = 1200d,
        ChangePercent = 3d,
        TurnoverRate = 6d,
        Amount = 1_000_000_000d,
        MarketCap = 100_000_000_000d,
        Change60d = 25d,
        ChangeYtd = 35d,
        MainNetInflow = 60_000_000d,
        UpCount = 40,
        DownCount = 10,
        FlatCount = 5,
        LeaderName = "龙头股份",
        LeaderChangePercent = 9.98d,
    };

    private static List<SectorDailyBar> MakeBars(int count, DateOnly end, Func<int, double> closeAt)
    {
        var start = end.AddDays(-(count - 1));
        var bars = new List<SectorDailyBar>(count);
        for (var i = 0; i < count; i++)
        {
            var close = closeAt(i);
            var previous = i == 0 ? close : closeAt(i - 1);
            bars.Add(new SectorDailyBar
            {
                Date = start.AddDays(i),
                Open = previous,
                Close = close,
                High = Math.Max(previous, close) * 1.01d,
                Low = Math.Min(previous, close) * 0.99d,
                Volume = 1_000_000d + i * 5_000d,
                Amount = 100_000_000d * (1d + i / 200d),
                ChangePercent = previous > 0 ? (close / previous - 1d) * 100d : 0d,
                TurnoverRate = 2d,
            });
        }

        return bars;
    }
}
