using StockLab.Core.Data.News;
using Xunit;

namespace StockLab.Tests;

/// <summary>相关文章解析（东方财富 JSONP）。</summary>
public sealed class NewsTests
{
    private const string Jsonp = "cb({\"code\":0,\"msg\":\"OK\",\"result\":{\"cmsArticleWebOld\":[{\"date\":\"2026-12-01 17:22:33\",\"title\":\"<em>贵州茅台</em>大宗交易\",\"content\":\"成交金额3914万元\",\"mediaName\":\"东方财富\",\"url\":\"http://x/1.html\"}]}})";

    [Fact]
    public void Parse_ShouldReadJsonpAndStripTags()
    {
        var items = EastmoneyNewsSource.Parse(Jsonp);

        Assert.Single(items);
        Assert.Equal("贵州茅台大宗交易", items[0].Title);
        Assert.Equal("东方财富", items[0].Media);
        Assert.Equal(2026, items[0].Time.Year);
        Assert.Equal("http://x/1.html", items[0].Url);
    }

    [Fact]
    public void Parse_WithInvalidJson_ShouldReturnEmpty()
    {
        Assert.Empty(EastmoneyNewsSource.Parse("not json"));
        Assert.Empty(EastmoneyNewsSource.Parse(string.Empty));
    }
}