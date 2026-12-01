// ********************************************
//  ClassName：       TencentBarSource.cs
//  CreateTime：      2026-11-30  16:24
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  16:28
//  UpdateAuthor：    DeepSeek
// ********************************************

using System.Text.Json;
using StockLab.Core.Models;

namespace StockLab.Core.Data;

/// <summary>
/// 腾讯财经日线数据源（前复权）。
/// <para>接口：web.ifzq.gtimg.cn/appstock/app/fqkline/get，单次最多约 640 根，需向前翻页。</para>
/// </summary>
public sealed class TencentBarSource : IBarSource
{
    private const int RowsPerRequest = 640;

    private const int MaxPages = 16;

    private static readonly HttpClient Http = CreateHttpClient();

    public string Name => "腾讯财经";

    public bool IsOffline => false;

    /// <inheritdoc />
    public async Task<BarSeries> GetDailyBarsAsync(SymbolInfo symbol, DateTime from, DateTime to, CancellationToken cancellationToken = default)
    {
        var bars = new List<Bar>();
        string? name = null;
        var pageEnd = to.Date;
        var source = symbol.TencentId;

        for (var page = 0; page < MaxPages; page++)
        {
            var url = $"https://web.ifzq.gtimg.cn/appstock/app/fqkline/get"
                      + $"?param={source},day,{from:yyyy-MM-dd},{pageEnd:yyyy-MM-dd},{RowsPerRequest},qfq";

            using var doc = JsonDocument.Parse(await Http.GetStringAsync(url, cancellationToken).ConfigureAwait(false));
            if (!doc.RootElement.TryGetProperty("data", out var data) ||
                !data.TryGetProperty(source, out var node))
            {
                throw new InvalidOperationException($"腾讯行情未返回 {source} 的数据，请确认代码是否正确。");
            }

            if (name is null &&
                node.TryGetProperty("qt", out var qt) &&
                qt.TryGetProperty(source, out var quote) &&
                quote.ValueKind == JsonValueKind.Array &&
                quote.GetArrayLength() > 1)
            {
                name = quote[1].GetString();
            }

            var rows = ReadRows(node);
            if (rows.Count == 0)
            {
                break;
            }

            bars.AddRange(rows);

            var earliest = rows[0].Date.Date;
            if (earliest <= from.Date || rows.Count < RowsPerRequest)
            {
                break;
            }

            // 本页已顶到 count 上限，继续向更早的区间翻页
            pageEnd = earliest.AddDays(-1);
            if (pageEnd <= from.Date)
            {
                break;
            }
        }

        var merged = bars
            .Where(b => b.Date >= from.Date && b.Date <= to.Date && b.Close > 0)
            .GroupBy(b => b.Date.Date)
            .Select(g => g.First())
            .OrderBy(b => b.Date)
            .ToList();

        if (merged.Count == 0)
        {
            throw new InvalidOperationException("腾讯行情返回的日线为空，可能是停牌或代码不存在。");
        }

        return new BarSeries
        {
            Symbol = symbol.TencentId,
            Name = string.IsNullOrWhiteSpace(name) ? symbol.Code : name!,
            SourceName = Name,
            IsDemo = false,
            Bars = merged,
        };
    }

    /// <summary>兼容 qfqday（前复权）与 day（不复权）两种节点。</summary>
    private static List<Bar> ReadRows(JsonElement node)
    {
        JsonElement rows = default;
        var found = false;

        foreach (var key in new[] { "qfqday", "day" })
        {
            if (node.TryGetProperty(key, out var arr) && arr.ValueKind == JsonValueKind.Array && arr.GetArrayLength() > 0)
            {
                rows = arr;
                found = true;
                break;
            }
        }

        var result = new List<Bar>();
        if (!found)
        {
            return result;
        }

        foreach (var row in rows.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Array || row.GetArrayLength() < 5)
            {
                continue;
            }

            // 腾讯顺序：[日期, 开盘, 收盘, 最高, 最低, 成交量]
            if (!DateTime.TryParse(row[0].GetString(), out var date))
            {
                continue;
            }

            var open = ToDouble(row[1]);
            var close = ToDouble(row[2]);
            var high = ToDouble(row[3]);
            var low = ToDouble(row[4]);
            var volume = row.GetArrayLength() > 5 ? ToDouble(row[5]) : 0d;

            if (open <= 0 || close <= 0 || high <= 0 || low <= 0)
            {
                continue;
            }

            result.Add(new Bar(date.Date, open, Math.Max(high, Math.Max(open, close)), Math.Min(low, Math.Min(open, close)), close, volume));
        }

        return result;
    }

    private static double ToDouble(JsonElement element) =>
        element.ValueKind switch
        {
            JsonValueKind.Number => element.GetDouble(),
            JsonValueKind.String => double.TryParse(element.GetString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var v) ? v : 0d,
            _ => 0d,
        };

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) StockLab/1.0");
        client.DefaultRequestHeaders.TryAddWithoutValidation("Referer", "https://gu.qq.com/");
        return client;
    }
}
