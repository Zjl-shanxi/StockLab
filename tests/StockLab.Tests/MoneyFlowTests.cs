// ********************************************
//  ClassName：       MoneyFlowTests.cs
//  CreateTime：      2026-11-30  23:48
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-01  04:30
//  UpdateAuthor：    DeepSeek
// ********************************************

using StockLab.Core.Data;
using StockLab.Core.Data.Realtime;
using Xunit;

namespace StockLab.Tests;

/// <summary>资金流向解析测试：主力 / 大单 / 超大单净流入与累计。</summary>
public class MoneyFlowTests
{
    /// <summary>东财 fflow 报文应按固定字段位解析出主力净流入、占比与收盘价。</summary>
    [Fact]
    public void Parse_ShouldReadMainNetAndPercent()
    {
        const string json = """
            {"rc":0,"data":{"name":"贵州茅台","klines":[
              "2026-11-26,288492400.0,-165478.0,-288326912.0,341643120.0,-53150720.0,6.08,-0.00,-6.07,7.20,-1.12,1469.00,-0.40,0.00,0.00",
              "2026-11-27,-99238944.0,-393239.0,99632176.0,-22303072.0,-76935872.0,-1.70,-0.01,1.70,-0.38,-1.32,1472.36,0.23,0.00,0.00",
              "2026-11-30,-265760608.0,-325343.0,266085936.0,-489136256.0,223375648.0,-3.79,-0.00,3.80,-6.98,3.19,1465.50,-0.47,0.00,0.00"
            ]}}
            """;

        var series = EastmoneyMoneyFlowSource.Parse(json, SymbolParser.Parse("600519"));

        Assert.NotNull(series);
        Assert.Equal(3, series!.Points.Count);
        Assert.Equal("贵州茅台", series.Name);

        var latest = series.Latest!;
        Assert.Equal(new DateTime(2026, 11, 30), latest.Date);
        Assert.Equal(-265760608d, latest.MainNet, 0.01d);
        Assert.Equal(-489136256d, latest.LargeNet, 0.01d);
        Assert.Equal(223375648d, latest.SuperNet, 0.01d);
        Assert.Equal(-3.79d, latest.MainPct, 0.001d);
        Assert.Equal(1465.5d, latest.Close, 0.001d);
        Assert.False(latest.IsInflow);
    }

    /// <summary>累计应为最近 N 个交易日的简单相加。</summary>
    [Fact]
    public void SumMain_ShouldAccumulateRecentDays()
    {
        const string json = """
            {"data":{"name":"测试","klines":[
              "2026-11-26,100.0,0,0,0,0,0,0,0,0,0,10,0,0,0",
              "2026-11-27,-50.0,0,0,0,0,0,0,0,0,0,10,0,0,0",
              "2026-11-30,30.0,0,0,0,0,0,0,0,0,0,10,0,0,0"
            ]}}
            """;

        var series = EastmoneyMoneyFlowSource.Parse(json, SymbolParser.Parse("600519"))!;

        Assert.Equal(30d, series.SumMain(1), 0.001d);
        Assert.Equal(-20d, series.SumMain(2), 0.001d);
        Assert.Equal(80d, series.SumMain(3), 0.001d);
        Assert.Equal(80d, series.SumMain(99), 0.001d);
    }

    /// <summary>没有数据时应返回 null，而不是抛异常。</summary>
    [Fact]
    public void Parse_WhenEmpty_ShouldReturnNull()
    {
        Assert.Null(EastmoneyMoneyFlowSource.Parse("{\"data\":{\"klines\":[]}}", SymbolParser.Parse("600519")));
        Assert.Null(EastmoneyMoneyFlowSource.Parse("not json", SymbolParser.Parse("600519")));
    }
}
