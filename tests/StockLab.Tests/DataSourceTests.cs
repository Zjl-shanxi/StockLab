// ********************************************
//  ClassName：       DataSourceTests.cs
//  CreateTime：      2026-11-30  19:56
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  20:04
//  UpdateAuthor：    DeepSeek
// ********************************************

using StockLab.Core.Data;
using StockLab.Core.Models;
using Xunit;

namespace StockLab.Tests;

/// <summary>数据源解析与平台注册表测试。</summary>
public class DataSourceTests
{
    /// <summary>同花顺 JSONP 外壳应能取出名称与 data 字符串。</summary>
    [Fact]
    public void ThsPayload_ShouldStripJsonpWrapper()
    {
        const string text =
            "quotebridge_v6_line_hs_600519_01_last({\"num\":2,\"name\":\"\\u8d35\\u5dde\\u8305\\u53f0\"," +
            "\"data\":\"20240102,1680.00,1700.00,1670.00,1690.00,123456,200000000.00,0.3;\"});";

        var payload = TonghuashunBarSource.ParsePayload(text);

        Assert.NotNull(payload);
        Assert.Equal("贵州茅台", payload!.Name);
        Assert.Contains("20240102", payload.Data);
    }

    /// <summary>同花顺行情列顺序为「日期,开,高,低,收,量」，需正确映射。</summary>
    [Fact]
    public void ThsRows_ShouldMapOpenHighLowClose()
    {
        var bars = TonghuashunBarSource.ParseRows(
            "20240102,1680.5,1700.2,1670.1,1690.9,123456,2000000.00,0.3;20240103,1691.0,1702.0,1688.0,1699.5,223344,3000000.00,0.4;");

        Assert.Equal(2, bars.Count);

        var first = bars[0];
        Assert.Equal(new DateTime(2024, 1, 2), first.Date);
        Assert.Equal(1680.5d, first.Open, 6);
        Assert.Equal(1700.2d, first.High, 6);
        Assert.Equal(1670.1d, first.Low, 6);
        Assert.Equal(1690.9d, first.Close, 6);
    }

    /// <summary>非法行应被跳过而不是抛异常。</summary>
    [Fact]
    public void ThsRows_ShouldSkipInvalidRows()
    {
        var bars = TonghuashunBarSource.ParseRows("bad;20240102,1,2,0.5;20240103,10,11,9,10.5,100;");

        Assert.Single(bars);
        Assert.Equal(new DateTime(2024, 1, 3), bars[0].Date);
    }

    /// <summary>自动模式应覆盖腾讯、同花顺、东方财富，且离线源不在自动链里。</summary>
    [Fact]
    public void Registry_ShouldExposeOnlineChainAndOfflineSource()
    {
        var chain = DataProviderRegistry.AutoChain.Select(x => x.Id).ToArray();

        Assert.Equal(new[] { "tencent", "ths", "eastmoney" }, chain);
        Assert.NotNull(DataProviderRegistry.Find("ths"));
        Assert.NotNull(DataProviderRegistry.Find("demo"));
        Assert.Equal(DataProviderKind.Offline, DataProviderRegistry.Offline.Kind);
        Assert.True(DataProviderRegistry.Offline.ProviderIdIsOffline());
    }

    /// <summary>指数需要同时提供三套平台编码。</summary>
    [Fact]
    public void IndexCatalog_ShouldMapAllProviders()
    {
        foreach (var index in IndexCatalog.All)
        {
            Assert.False(string.IsNullOrWhiteSpace(index.TencentId));
            Assert.False(string.IsNullOrWhiteSpace(index.EastmoneySecId));
            Assert.StartsWith("hs_", index.TonghuashunId);
        }

        Assert.Equal("hs_1B0300", IndexCatalog.Get("000300").TonghuashunId);
    }

    /// <summary>CSV 解析应识别表头并映射列。</summary>
    [Fact]
    public void CsvLoader_ShouldParseHeaderAndRows()
    {
        const string csv = "日期,开盘,最高,最低,收盘,成交量\n2024-01-02,10.0,10.8,9.9,10.5,1000\n2024-01-03,10.5,11.0,10.4,10.9,1200\n";

        var ok = CsvBarLoader.TryLoad(csv, out var bars, out var error);

        Assert.True(ok, error);
        Assert.Equal(2, bars.Count);
        Assert.Equal(10.5d, bars[0].Close, 6);
        Assert.Equal(10.8d, bars[0].High, 6);
    }

    /// <summary>离线演示数据应可复现，并覆盖请求区间。</summary>
    [Fact]
    public async Task DemoSource_ShouldBeDeterministicAndCoverRange()
    {
        var symbol = SymbolParser.Parse("510500");
        var from = new DateTime(2023, 1, 1);
        var to = new DateTime(2024, 12, 31);
        var source = new DemoBarSource();

        var first = await source.GetDailyBarsAsync(symbol, from, to);
        var second = await source.GetDailyBarsAsync(symbol, from, to);

        Assert.NotEmpty(first.Bars);
        Assert.Equal(first.Bars.Count, second.Bars.Count);
        Assert.Equal(first.Bars[0].Close, second.Bars[0].Close, 6);
        Assert.True(first.Bars[0].Date >= from && first.Bars[^1].Date <= to);
        Assert.True(first.IsDemo);
        Assert.All(first.Bars, b => Assert.True(b.High >= b.Low && b.Low > 0));
    }

    /// <summary>代码解析需兼容多种写法并推断交易所。</summary>
    [Theory]
    [InlineData("600519", "sh", "sh600519")]
    [InlineData("sh600519", "sh", "sh600519")]
    [InlineData("600519.SH", "sh", "sh600519")]
    [InlineData("000001", "sz", "sz000001")]
    [InlineData("510500", "sh", "sh510500")]
    [InlineData("159915", "sz", "sz159915")]
    [InlineData("300750", "sz", "sz300750")]
    public void SymbolParser_ShouldNormalizeInput(string raw, string market, string tencentId)
    {
        var ok = SymbolParser.TryParse(raw, out var symbol, out var error);

        Assert.True(ok, error);
        Assert.Equal(market, symbol.Market);
        Assert.Equal(tencentId, symbol.TencentId);
    }

    /// <summary>非法代码应给出可读提示。</summary>
    [Theory]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("60051")]
    public void SymbolParser_ShouldRejectInvalidInput(string raw)
    {
        var ok = SymbolParser.TryParse(raw, out _, out var error);

        Assert.False(ok);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }
}

/// <summary>测试辅助。</summary>
internal static class DataProviderTestExtensions
{
    /// <summary>离线源判定辅助，避免在测试中散布类型判断。</summary>
    public static bool ProviderIdIsOffline(this DataProviderInfo info) =>
        info.Id == DataProviderRegistry.OfflineProviderId && info.Kind == DataProviderKind.Offline;
}
