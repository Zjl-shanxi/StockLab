// ********************************************
//  ClassName：       EastmoneyLimitUpSource.cs
//  CreateTime：      2026-12-02  15:32
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-02  15:38
//  UpdateAuthor：    DeepSeek
//  ********************************************

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using StockLab.Core.Models;

namespace StockLab.Core.Data.LimitUp;

/// <summary>
/// 东方财富涨停板池 / 炸板池：
/// 涨停池给出连板数、首封时间、炸板次数，炸板池用来标记「断板」。
/// </summary>
public sealed class EastmoneyLimitUpSource
{
    private const string Token = "7eea3edcaed734bea9cbfc24409ed989";

    private static readonly HttpClient Http = CreateClient();

    /// <summary>最近一次失败原因。</summary>
    public static string? LastError { get; private set; }

    private static HttpClient CreateClient()
    {
        var handler = new HttpClientHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.GZip
                | System.Net.DecompressionMethods.Deflate
                | System.Net.DecompressionMethods.Brotli,
        };

        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(6) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) StockLab/1.0");
        client.DefaultRequestHeaders.TryAddWithoutValidation("Referer", "https://quote.eastmoney.com/");
        return client;
    }

    /// <summary>抓当日涨停梯队与断板。</summary>
    public async Task<LimitUpSnapshot> FetchAsync(DateOnly? date = null, CancellationToken cancellationToken = default)
    {
        var day = date ?? DateOnly.FromDateTime(DateTime.Today);
        var tradeDate = day.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

        var ztTask = FetchPoolAsync("getTopicZTPool", tradeDate, cancellationToken);
        var zbTask = FetchPoolAsync("getTopicZBPool", tradeDate, cancellationToken);
        var pools = await Task.WhenAll(ztTask, zbTask).ConfigureAwait(false);

        var up = pools[0];
        var failed = pools[1];

        if (up.Count == 0 && failed.Count == 0)
        {
            return new LimitUpSnapshot { Date = tradeDate };
        }

        var failedCodes = failed.Select(s => s.Code).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var stocks = up.ToList();
        foreach (var item in failed)
        {
            if (!failedCodes.Contains(item.Code))
            {
                continue;
            }

            stocks.Add(new LimitUpStock
            {
                Code = item.Code,
                Name = item.Name,
                Boards = Math.Max(1, item.Boards),
                Sector = item.Sector,
                SealTime = item.SealTime,
                OpenTimes = item.OpenTimes,
                IsFailed = true,
            });
        }

        var ladders = stocks
            .GroupBy(s => s.Boards)
            .OrderByDescending(g => g.Key)
            .Select(g => new LadderGroup
            {
                Title = g.Key <= 1 ? "首板" : $"{g.Key}连板",
                Stocks = g.OrderBy(s => s.SealTime, StringComparer.Ordinal).ToList(),
            })
            .ToList();

        return new LimitUpSnapshot
        {
            Date = tradeDate,
            Total = up.Count,
            FailedTotal = failed.Count,
            Ladders = ladders,
        };
    }

    private static async Task<List<LimitUpStock>> FetchPoolAsync(string api, string tradeDate, CancellationToken cancellationToken)
    {
        var url = $"https://push2ex.eastmoney.com/{api}?ut={Token}&dpt=wz.ztzt&Pageindex=0&pagesize=200&sort=fbt%3Aasc&date={tradeDate}";

        try
        {
            var body = await Http.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
            return ParsePool(body).ToList();
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            LastError = ex.GetType().Name;
            return new List<LimitUpStock>();
        }
    }

    /// <summary>解析涨停/炸板池 JSON。</summary>
    public static IReadOnlyList<LimitUpStock> ParsePool(string json)
    {
        try
        {
            var node = JsonNode.Parse(json);
            if (node?["data"]?["pool"] is not JsonArray pool)
            {
                return Array.Empty<LimitUpStock>();
            }

            var list = new List<LimitUpStock>(pool.Count);
            foreach (var item in pool)
            {
                if (item is null)
                {
                    continue;
                }

                var code = item["c"]?.GetValue<string>() ?? string.Empty;
                var name = item["n"]?.GetValue<string>() ?? string.Empty;
                if (code.Length == 0 || name.Length == 0)
                {
                    continue;
                }

                var sealRaw = ToInt(item["fbt"]);
                var openTimes = ToInt(item["zbc"]);
                var sealTime = sealRaw >= 100000
                    ? $"{sealRaw / 10000:00}:{sealRaw / 100 % 100:00}:{sealRaw % 100:00}"
                    : sealRaw > 0
                        ? $"0{sealRaw / 10000}:{sealRaw / 100 % 100:00}:{sealRaw % 100:00}"
                        : "--:--:--";

                list.Add(new LimitUpStock
                {
                    Code = code,
                    Name = name,
                    Boards = Math.Max(1, ToInt(item["lbc"])),
                    Sector = item["hybk"]?.GetValue<string>() ?? string.Empty,
                    SealTime = sealTime,
                    OpenTimes = openTimes,
                    IsOneLine = sealRaw > 0 && sealRaw <= 93100 && openTimes == 0,
                });
            }

            return list;
        }
        catch (JsonException)
        {
            return Array.Empty<LimitUpStock>();
        }
    }

    private static int ToInt(JsonNode? node)
    {
        if (node is null)
        {
            return 0;
        }

        return node is JsonValue value && value.TryGetValue<int>(out var number) ? number : 0;
    }
}
