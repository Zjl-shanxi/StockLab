using System.Linq;
using StockLab.Core.Services;
using Xunit;

namespace StockLab.Tests;

/// <summary>持仓截图识别结果解析。</summary>
public sealed class ImportParserTests
{
    [Fact]
    public void Parse_ShouldReadPlainJson()
    {
        var items = HoldingImportParser.Parse("[{\"code\":\"600519\",\"name\":\"贵州茅台\",\"cost\":1420.5,\"shares\":200}]");

        Assert.Single(items);
        Assert.Equal("600519", items[0].Symbol);
        Assert.Equal(1420.5, items[0].Cost, 3);
        Assert.Equal(200, items[0].Shares, 3);
    }

    [Fact]
    public void Parse_ShouldTolerateFenceAndChatter()
    {
        const string text = "识别结果如下：\n```json\n[{\"code\":\"000158\",\"name\":\"常山北明\",\"cost\":18.5,\"shares\":\"1,000\"}]\n```\n以上。";
        var items = HoldingImportParser.Parse(text);

        Assert.Single(items);
        Assert.Equal(1000, items[0].Shares, 3);
    }

    [Fact]
    public void Parse_ShouldAcceptChineseKeys()
    {
        var items = HoldingImportParser.Parse("[{\"代码\":\"510500\",\"名称\":\"中证500ETF\",\"成本价\":6.2,\"数量\":20000}]");

        Assert.Single(items);
        Assert.Equal("510500", items[0].Symbol);
        Assert.Equal(20000, items[0].Shares, 3);
    }

    [Fact]
    public void Parse_ShouldSkipIncompleteRows()
    {
        var items = HoldingImportParser.Parse("[{\"code\":\"600519\"},{\"code\":\"\",\"cost\":1,\"shares\":1}]");
        Assert.Empty(items);
    }

    [Fact]
    public void Parse_WithGarbage_ShouldReturnEmpty()
    {
        Assert.Empty(HoldingImportParser.Parse("抱歉我不知道"));
        Assert.Empty(HoldingImportParser.Parse(null));
    }
}
