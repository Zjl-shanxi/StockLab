// ********************************************
//  ClassName：       EastmoneySectorSource.cs
//  CreateTime：      2026-12-02  15:00
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-02  15:06
//  UpdateAuthor：    DeepSeek
//  ********************************************

using System.Text.Json;
using System.Text.Json.Nodes;
using StockLab.Core.Models;

namespace StockLab.Core.Data.Sectors;

/// <summary>
/// 东方财富板块行情：<c>m:90+t:2</c> 为行业板块，<c>m:90+t:3</c> 为概念板块。
/// 涨榜与跌榜各取一段，前端按涨跌幅排序展示。
/// </summary>
public sealed class EastmoneySectorSource
{
    private const string Path = "/api/qt/clist/get";

    // 东财有多个行情子域，单点被限流时轮询其它主机（实测出现过整域暂时不可用）
    private static readonly string[] Hosts =
    {
        "https://push2.eastmoney.com",
        "http://push2.eastmoney.com",
        "https://push2delay.eastmoney.com",

        "http://7.push2.eastmoney.com",
    };

    private static readonly HttpClient Http = CreateClient();

    /// <summary>最近一次失败原因（便于界面显示）。</summary>
    public static string? LastError { get; private set; }

    private static HttpClient CreateClient()
    {
        var handler = new HttpClientHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.GZip
                | System.Net.DecompressionMethods.Deflate
                | System.Net.DecompressionMethods.Brotli,
        };

        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(3) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) StockLab/1.0");
        client.DefaultRequestHeaders.TryAddWithoutValidation("Referer", "https://quote.eastmoney.com/");
        return client;
    }

    /// <summary>抓取热门板块（涨幅榜 + 跌幅榜）。</summary>
    /// <param name="top">每侧数量。</param>
    /// <param name="concept">true 取概念板块，false 取行业板块。</param>
    public async Task<IReadOnlyList<SectorQuote>> FetchAsync(
        int top = 10,
        bool concept = false,
        CancellationToken cancellationToken = default)
    {
        var market = concept ? "m:90+t:3" : "m:90+t:2";
        var gainers = await FetchSideAsync(market, top, descending: true, cancellationToken).ConfigureAwait(false);
        var losers = await FetchSideAsync(market, top, descending: false, cancellationToken).ConfigureAwait(false);

        var merged = new Dictionary<string, SectorQuote>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in gainers.Concat(losers))
        {
            merged[item.Code] = item;
        }

        return merged.Values
            .OrderByDescending(s => s.ChangePercent)
            .ToList();
    }

    private static async Task<IReadOnlyList<SectorQuote>> FetchSideAsync(
        string market,
        int top,
        bool descending,
        CancellationToken cancellationToken)
    {
        var query = $"?pn=1&pz={Math.Clamp(top, 1, 50)}&po={(descending ? 1 : 0)}&np=1&fltt=2&invt=2&fid=f3"
            + $"&fs={market}&fields=f12,f14,f3,f2,f4,f6";

        foreach (var host in Hosts)
        {
            try
            {
                var body = await Http.GetStringAsync(host + Path + query, cancellationToken).ConfigureAwait(false);
                var list = Parse(body);
                if (list.Count > 0)
                {
                    LastError = null;
                    return list;
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                var name = host.Replace("https://", string.Empty).Replace("http://", string.Empty);
                LastError = name + " → " + ex.GetType().Name;
            }
        }

        return Array.Empty<SectorQuote>();
    }
    /// <summary>解析返回的 diff 数组。</summary>
    public static IReadOnlyList<SectorQuote> Parse(string json)
    {
        try
        {
            var node = JsonNode.Parse(json);
            if (node?["data"]?["diff"] is not JsonArray diff)
            {
                return Array.Empty<SectorQuote>();
            }

            var list = new List<SectorQuote>(diff.Count);
            foreach (var item in diff)
            {
                if (item is null)
                {
                    continue;
                }

                var code = item["f12"]?.GetValue<string>();
                var name = item["f14"]?.GetValue<string>();
                if (string.IsNullOrWhiteSpace(code) || string.IsNullOrWhiteSpace(name))
                {
                    continue;
                }

                list.Add(new SectorQuote(
                    code,
                    name,
                    ToDouble(item["f3"]),
                    ToDouble(item["f2"]),
                    ToDouble(item["f4"])));
            }

            return list;
        }
        catch (JsonException)
        {
            return Array.Empty<SectorQuote>();
        }
    }

    private static double ToDouble(JsonNode? node)
    {
        if (node is null)
        {
            return 0d;
        }

        return node is JsonValue value && value.TryGetValue<double>(out var number) ? number : 0d;
    }
}
