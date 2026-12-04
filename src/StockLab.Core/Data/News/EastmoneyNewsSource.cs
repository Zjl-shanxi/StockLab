// ********************************************
//  ClassName：       EastmoneyNewsSource.cs
//  CreateTime：      2026-12-02  12:22
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-02  12:30
//  UpdateAuthor：    DeepSeek
//  ********************************************

using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using StockLab.Core.Models;

namespace StockLab.Core.Data.News;

/// <summary>
/// 东方财富资讯搜索：按关键词（股票名称）搜新闻，返回标题 / 时间 / 来源 / 链接 / 摘要。
/// 接口是 JSONP，去掉回调包装后就是普通 JSON。
/// </summary>
public sealed class EastmoneyNewsSource
{
    private const string Endpoint = "https://search-api-web.eastmoney.com/search/jsonp";

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var handler = new HttpClientHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.GZip
                | System.Net.DecompressionMethods.Deflate
                | System.Net.DecompressionMethods.Brotli,
        };

        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) StockLab/1.0");
        client.DefaultRequestHeaders.TryAddWithoutValidation("Referer", "https://so.eastmoney.com/");
        return client;
    }

    /// <summary>按关键词搜索资讯。</summary>
    public async Task<IReadOnlyList<NewsItem>> SearchAsync(
        string keyword,
        int count = 10,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(keyword))
        {
            return Array.Empty<NewsItem>();
        }

        var param = new JsonObject
        {
            ["uid"] = string.Empty,
            ["keyword"] = keyword.Trim(),
            ["type"] = new JsonArray("cmsArticleWebOld"),
            ["client"] = "web",
            ["clientType"] = "web",
            ["clientVersion"] = "curr",
            ["param"] = new JsonObject
            {
                ["cmsArticleWebOld"] = new JsonObject
                {
                    ["searchScope"] = "default",
                    ["sort"] = "time",
                    ["pageIndex"] = 1,
                    ["pageSize"] = Math.Clamp(count, 1, 30),
                    ["preTag"] = string.Empty,
                    ["postTag"] = string.Empty,
                },
            },
        };

        var url = $"{Endpoint}?cb=cb&param={Uri.EscapeDataString(param.ToJsonString())}";

        try
        {
            var body = await Http.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
            return Parse(body).Take(count).ToList();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            return Array.Empty<NewsItem>();
        }
    }

    /// <summary>解析 JSONP / JSON 响应。</summary>
    public static IReadOnlyList<NewsItem> Parse(string body)
    {
        var json = StripJsonp(body);
        if (string.IsNullOrWhiteSpace(json))
        {
            return Array.Empty<NewsItem>();
        }

        try
        {
            var node = JsonNode.Parse(json);
            var array = node?["result"]?["cmsArticleWebOld"] as JsonArray;
            if (array is null)
            {
                return Array.Empty<NewsItem>();
            }

            var list = new List<NewsItem>(array.Count);
            foreach (var item in array)
            {
                if (item is null)
                {
                    continue;
                }

                var title = Clean(item["title"]?.GetValue<string>());
                if (string.IsNullOrWhiteSpace(title))
                {
                    continue;
                }

                list.Add(new NewsItem
                {
                    Title = title,
                    Time = ParseTime(item["date"]?.GetValue<string>()),
                    Media = Clean(item["mediaName"]?.GetValue<string>()),
                    Url = item["url"]?.GetValue<string>() ?? string.Empty,
                    Summary = Trim(Clean(item["content"]?.GetValue<string>()), 180),
                });
            }

            return list;
        }
        catch (JsonException)
        {
            return Array.Empty<NewsItem>();
        }
    }

    private static string StripJsonp(string body)
    {
        var start = body.IndexOf('(');
        var end = body.LastIndexOf(')');
        return start >= 0 && end > start ? body[(start + 1)..end] : body;
    }

    private static DateTime ParseTime(string? text) =>
        DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var value)
            ? value
            : DateTime.MinValue;

    private static string Clean(string? html)
    {
        if (string.IsNullOrWhiteSpace(html))
        {
            return string.Empty;
        }

        var text = Regex.Replace(html, "<[^>]+>", string.Empty);
        text = text.Replace("&nbsp;", " ").Replace("&amp;", "&").Replace("&quot;", "\"").Replace("&lt;", "<").Replace("&gt;", ">");
        return Regex.Replace(text, "\\s+", " ").Trim();
    }

    private static string Trim(string text, int max) =>
        text.Length <= max ? text : text[..max] + "…";
}
