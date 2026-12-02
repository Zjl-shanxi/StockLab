// ********************************************
//  ClassName：       RealtimeQuoteTests.cs
//  CreateTime：      2026-11-30  21:36
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-01  02:00
//  UpdateAuthor：    DeepSeek
// ********************************************

using StockLab.Core.Data;
using StockLab.Core.Data.Realtime;
using StockLab.Core.Models;
using StockLab.Core.Services;
using Xunit;

namespace StockLab.Tests;

/// <summary>日间监测相关测试：两个数据源的报文解析、交易时段判断、盘中重算口径。</summary>
public class RealtimeQuoteTests
{
    private const double Tolerance = 1e-6;

    /// <summary>东财 ulist 报文应解析出现价 / 昨收 / 成交量 / 名称，并识别交易所。</summary>
    [Fact]
    public void Eastmoney_ShouldParseQuotes()
    {
        const string json = """
            {"rc":0,"data":{"total":2,"diff":[
              {"f2":6.595,"f3":2.98,"f4":0.191,"f5":9601079,"f6":6220840023.0,"f12":"510500","f13":1,"f14":"中证500ETF南方","f15":6.635,"f16":6.331,"f17":6.41,"f18":6.404,"f124":1796026304},
              {"f2":1465.5,"f3":-0.47,"f4":-6.86,"f5":47754,"f6":7007969842.0,"f12":"600519","f13":1,"f14":"贵州茅台","f15":1490.0,"f16":1456.36,"f17":1465.0,"f18":1472.36,"f124":1796026307}
            ]}}
            """;

        var symbols = new[]
        {
            SymbolParser.Parse("510500"),
            SymbolParser.Parse("600519"),
        };

        var quotes = EastmoneyRealtimeSource.Parse(json, symbols);

        Assert.Equal(2, quotes.Count);

        var etf = quotes["sh510500"];
        Assert.Equal(6.595d, etf.Price, Tolerance);
        Assert.Equal(6.404d, etf.PrevClose, Tolerance);
        Assert.Equal(9601079d, etf.Volume, Tolerance);
        Assert.Equal("中证500ETF南方", etf.Name);
        Assert.Equal(0.0298d, etf.ChangeRate, 1e-4);

        var stock = quotes["sh600519"];
        Assert.Equal(-0.0047d, stock.ChangeRate, 1e-4);
        Assert.True(stock.IsValid);
    }

    /// <summary>腾讯 <c>v_xxx="a~b~c…"</c> 报文应按固定下标解析。</summary>
    [Fact]
    public void Tencent_ShouldParseQuotes()
    {
        const string text =
            "v_sh510500=\"1~中证500ETF南方~510500~6.595~6.404~6.410~9601079~4851828~4749251~6.595~9677~6.594~347~6.593~165~6.592~398~6.591~254~6.596~3578~6.597~556~6.598~172~6.599~22~6.600~1811~~20261130161455~0.191~2.98~6.635~6.331~6.595/9601079/6220840023~9601079~622084~6.43\";\n";

        var symbol = SymbolParser.Parse("510500");
        var quotes = TencentRealtimeSource.Parse(text, new[] { symbol });

        Assert.Single(quotes);

        var quote = quotes["sh510500"];
        Assert.Equal(6.595d, quote.Price, Tolerance);
        Assert.Equal(6.404d, quote.PrevClose, Tolerance);
        Assert.Equal(6.635d, quote.High, Tolerance);
        Assert.Equal(6.331d, quote.Low, Tolerance);
        Assert.Equal(new DateTime(2026, 11, 30, 16, 14, 55), quote.Time);
        Assert.Equal("中证500ETF南方", quote.Name);
    }

    /// <summary>交易时段判断：周末 / 午休 / 收盘后都不算交易中。</summary>
    [Theory]
    [InlineData("2026-11-30 09:30:00", true)]
    [InlineData("2026-11-30 11:20:00", true)]
    [InlineData("2026-11-30 12:10:00", false)]
    [InlineData("2026-11-30 13:30:00", true)]
    [InlineData("2026-11-30 15:30:00", false)]
    [InlineData("2026-11-28 10:00:00", false)]
    public void TradingSession_ShouldDetectTradingTime(string text, bool expected)
    {
        var now = DateTime.Parse(text);
        Assert.Equal(expected, TradingSession.IsTradingTime(now));
    }

    /// <summary>启动自动同步的门槛：开盘前 / 午休 / 收盘后都不该自动开监测。</summary>
    [Theory]
    [InlineData("2026-11-30 09:10:00", false)]
    [InlineData("2026-11-30 09:20:00", true)]
    [InlineData("2026-11-30 11:34:00", true)]
    [InlineData("2026-11-30 12:30:00", false)]
    [InlineData("2026-11-30 14:59:00", true)]
    [InlineData("2026-11-30 15:06:00", false)]
    public void TradingSession_GateForAutoStart(string text, bool expected)
    {
        var now = DateTime.Parse(text);
        Assert.Equal(expected, TradingSession.IsTradingTime(now));
    }

    /// <summary>盘中重算：现价替换收盘价、昨收录入行情、均线把现价当今日收盘、偏离率与信号同步刷新。</summary>
    [Fact]
    public void Compute_WithLiveQuote_ShouldOverrideClosePrice()
    {
        var bars = new List<Bar>();
        var start = new DateTime(2026, 11, 30).AddDays(-40);
        for (var i = 0; i < 40; i++)
        {
            var close = 10d + i * 0.1d;
            bars.Add(new Bar(start.AddDays(i), close, close, close, close, 1000d));
        }

        var series = new BarSeries { Symbol = "sh600000", Name = "浦发银行", Bars = bars };
        var options = new PortfolioOptions { MaPeriod = 20, BuyDeviation = -5, SellDeviation = 5 };
        var input = new HoldingInput { Symbol = "sh600000", Cost = 10d, Shares = 1000d };

        var quote = new RealtimeQuote
        {
            Symbol = "sh600000",
            Name = "浦发银行",
            Price = 15d,
            PrevClose = 13.9d,
            Open = 14d,
            High = 15.2d,
            Low = 13.8d,
            Volume = 5000d,
            Time = new DateTime(2026, 12, 1, 10, 30, 0),
        };

        var metrics = PortfolioService.Recalculate(input, series, options, quote);

        Assert.True(metrics.IsLive);
        Assert.Equal(15d, metrics.Price, Tolerance);
        Assert.Equal(13.9d, metrics.PrevClose, Tolerance);
        Assert.Equal(15d / 13.9d - 1d, metrics.DayChange, Tolerance);
        Assert.Equal((15d - 13.9d) * 1000d, metrics.DayProfit, Tolerance);
        Assert.Equal(new DateTime(2026, 12, 1), metrics.TradeDate);

        // 均线 = 前 19 个收盘（11.5 … 13.3）+ 现价 15 的均值
        var expectedMa = (Enumerable.Range(21, 19).Sum(i => 10d + i * 0.1d) + 15d) / 20d;
        Assert.Equal(expectedMa, metrics.MaValue, 1e-6);
        Assert.Equal((15d - expectedMa) / expectedMa * 100d, metrics.Deviation, 1e-6);

        // 量比：当日 5000 / 前 5 日均量 1000
        Assert.Equal(5d, metrics.VolumeRatio, Tolerance);
    }
}
