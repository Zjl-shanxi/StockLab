// ********************************************
//  ClassName：       EastmoneyRealtimeSource.cs
//  CreateTime：      2026-11-30  21:00
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-01  01:18
//  UpdateAuthor：    DeepSeek
// ********************************************

using System.Globalization;
using System.Text.Json;
using StockLab.Core.Models;

namespace StockLab.Core.Data.Realtime;

/// <summary>
/// 东方财富实时行情源（首选）：一次请求可拿多只标的的最新价、昨收、成交量与涨跌幅。
/// <para>接口：push2.eastmoney.com/api/qt/ulist.np/get，UTF-8 JSON，无需解码，适合盘中高频轮询。</para>
/// </summary>
public sealed class EastmoneyRealtimeSource : IRealtimeQuoteSource
{
    private const int MaxBatch = 60;

    private static readonly HttpClient Http = CreateHttpClient();

    public string Id => "eastmoney-realtime";

    public string Name => "东方财富";

    /// <inheritdoc />
    public async Task<RealtimeQuoteFetch> FetchAsync(IReadOnlyList<SymbolInfo> symbols, CancellationToken cancellationToken)
    {
        if (symbols.Count == 0)
        {
            return new RealtimeQuoteFetch();
        }

        var quotes = new Dictionary<string, RealtimeQuote>(StringComparer.OrdinalIgnoreCase);
        string? error = null;

        foreach (var chunk in symbols.Chunk(MaxBatch))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var secIds = string.Join(",", chunk.Select(s => s.EastmoneySecId).Where(s => !string.IsNullOrWhiteSpace(s)));
            var url = "https://push2.eastmoney.com/api/qt/ulist.np/get?fltt=2"
                      + $"&secids={secIds}"
                      + "&fields=f2,f3,f4,f5,f6,f12,f13,f14,f15,f16,f17,f18,f124";

            try
            {
                var text = await Http.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
                var parsed = Parse(text, chunk);
                foreach (var pair in parsed)
                {
                    quotes[pair.Key] = pair.Value;
                }

                if (parsed.Count == 0)
                {
                    error = "东方财富未返回实时行情";
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                error = ex.Message;
            }
        }

        return new RealtimeQuoteFetch
        {
            Quotes = quotes,
            Error = quotes.Count == 0 ? error ?? "东方财富未返回有效报价" : null,
        };
    }

    /// <summary>解析 ulist 接口返回的 JSON。</summary>
    internal static Dictionary<string, RealtimeQuote> Parse(string json, IReadOnlyList<SymbolInfo> symbols)
    {
        var quotes = new Dictionary<string, RealtimeQuote>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(json) || symbols.Count == 0)
        {
            return quotes;
        }

        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("data", out var data)
            || data.ValueKind != JsonValueKind.Object
            || !data.TryGetProperty("diff", out var diff)
            || diff.ValueKind != JsonValueKind.Array)
        {
            return quotes;
        }

        var byCode = symbols
            .GroupBy(s => s.Code, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        foreach (var item in diff.EnumerateArray())
        {
            var code = ReadString(item, "f12");
            if (string.IsNullOrWhiteSpace(code) || !byCode.TryGetValue(code!, out var symbol))
            {
                continue;
            }

            var price = ReadDouble(item, "f2");
            if (price <= 0)
            {
                continue;
            }

            var timestamp = ReadDouble(item, "f124");
            var time = timestamp > 0
                ? DateTimeOffset.FromUnixTimeSeconds((long)timestamp).ToLocalTime().DateTime
                : DateTime.Now;

            quotes[symbol.TencentId] = new RealtimeQuote
            {
                Symbol = symbol.TencentId,
                Name = ReadString(item, "f14") ?? symbol.Code,
                Price = price,
                PrevClose = ReadDouble(item, "f18"),
                Open = ReadDouble(item, "f17"),
                High = ReadDouble(item, "f15"),
                Low = ReadDouble(item, "f16"),
                Volume = ReadDouble(item, "f5"),
                Amount = ReadDouble(item, "f6"),
                Time = time,
                SourceName = "东方财富",
            };
        }

        return quotes;
    }

    private static string? ReadString(JsonElement item, string name) =>
        item.TryGetProperty(name, out var node) && node.ValueKind == JsonValueKind.String ? node.GetString() : null;

    private static double ReadDouble(JsonElement item, string name)
    {
        if (!item.TryGetProperty(name, out var node))
        {
            return 0d;
        }

        return node.ValueKind switch
        {
            JsonValueKind.Number => node.TryGetDouble(out var value) ? value : 0d,
            JsonValueKind.String => double.TryParse(node.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ? parsed : 0d,
            _ => 0d,
        };
    }

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) StockLab/1.0");
        client.DefaultRequestHeaders.TryAddWithoutValidation("Referer", "https://quote.eastmoney.com/");
        return client;
    }
}
