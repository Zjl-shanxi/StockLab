// ********************************************
//  ClassName：       TonghuashunBarSource.cs
//  CreateTime：      2026-11-30  19:20
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  19:34
//  UpdateAuthor：    DeepSeek
// ********************************************

using System.Globalization;
using System.Text.Json;
using StockLab.Core.Models;

namespace StockLab.Core.Data;

/// <summary>
/// 同花顺日线数据源（10jqka 公开行情接口，前复权）。
/// <para>
/// 接口形如 <c>https://d.10jqka.com.cn/v6/line/hs_600519/01/2024.js</c>，
/// 其中 <c>01</c> 为前复权（<c>00</c> 不复权、<c>02</c> 后复权），末段为年份，可按年回补长区间。
/// 返回体是 <c>quotebridge_v6_line_xxx({...})</c> 形式的 JSONP，data 字段为
/// <c>日期,开,高,低,收,成交量,成交额,...</c> 以分号分隔的字符串。
/// </para>
/// </summary>
public sealed class TonghuashunBarSource : IBarSource
{
    private const int MaxYears = 25;

    private static readonly HttpClient Http = CreateHttpClient();

    public string Name => "同花顺";

    public bool IsOffline => false;

    /// <inheritdoc />
    public async Task<BarSeries> GetDailyBarsAsync(
        SymbolInfo symbol,
        DateTime from,
        DateTime to,
        CancellationToken cancellationToken = default)
    {
        var thsId = ResolveIdentifier(symbol);
        var bars = new List<Bar>();
        string? name = null;
        var failures = 0;

        var firstYear = Math.Max(from.Year, 1990);
        var lastYear = to.Year;

        if (lastYear - firstYear > MaxYears)
        {
            firstYear = lastYear - MaxYears;
        }

        for (var year = firstYear; year <= lastYear; year++)
        {
            var url = $"https://d.10jqka.com.cn/v6/line/{thsId}/01/{year}.js";
            string text;

            try
            {
                text = await Http.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch
            {
                failures++;
                continue;
            }

            var payload = ParsePayload(text);
            if (payload is null)
            {
                failures++;
                continue;
            }

            name ??= payload.Name;
            bars.AddRange(ParseRows(payload.Data));
        }

        var merged = bars
            .Where(b => b.Date >= from.Date && b.Date <= to.Date && b.Close > 0)
            .GroupBy(b => b.Date.Date)
            .Select(g => g.First())
            .OrderBy(b => b.Date)
            .ToList();

        // 年度文件通常不含名称，用一次轻量请求补上，避免界面上只显示代码
        if (string.IsNullOrWhiteSpace(name))
        {
            name = await TryGetNameAsync(thsId, cancellationToken).ConfigureAwait(false);
        }

        if (merged.Count == 0)
        {
            throw new InvalidOperationException(
                failures > 0
                    ? $"同花顺未返回 {symbol.Code} 的日线（{firstYear}-{lastYear} 年均无有效数据）。"
                    : "同花顺返回的日线为空，可能是停牌或代码不存在。");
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

    /// <summary>从最近 140 根日线的返回体里取标的名称（年度文件不含 name 字段）。</summary>
    private static async Task<string?> TryGetNameAsync(string thsId, CancellationToken cancellationToken)
    {
        try
        {
            var text = await Http
                .GetStringAsync($"https://d.10jqka.com.cn/v6/line/{thsId}/01/last.js", cancellationToken)
                .ConfigureAwait(false);

            return ParsePayload(text)?.Name;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>同花顺股票代码为 hs_ + 6 位代码；指数使用内置映射（如 1B0300）。</summary>
    private static string ResolveIdentifier(SymbolInfo symbol)    {
        if (symbol.IsIndex)
        {
            var index = IndexCatalog.All.FirstOrDefault(x => x.Code == symbol.Code);
            if (index is not null && !string.IsNullOrEmpty(index.TonghuashunId))
            {
                return index.TonghuashunId;
            }
        }

        return "hs_" + symbol.Code;
    }

    /// <summary>解析 JSONP 外壳，取出 data 字符串与名称。</summary>
    internal static ThsPayload? ParsePayload(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var open = text.IndexOf("({", StringComparison.Ordinal);
        var close = text.LastIndexOf(')');
        if (open < 0 || close <= open + 1)
        {
            return null;
        }

        var json = text[(open + 1)..close];

        try
        {
            using var document = JsonDocument.Parse(json);
            var root = document.RootElement;

            var data = root.TryGetProperty("data", out var dataNode) ? dataNode.GetString() : null;
            var name = root.TryGetProperty("name", out var nameNode) ? nameNode.GetString() : null;

            return data is null ? null : new ThsPayload(name, data);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>解析 data 字段：日期,开,高,低,收,量,额,... 以分号分段。</summary>
    internal static List<Bar> ParseRows(string data)
    {
        var result = new List<Bar>();

        foreach (var segment in data.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = segment.Split(',');
            if (parts.Length < 6)
            {
                continue;
            }

            if (!DateTime.TryParseExact(parts[0], "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            {
                continue;
            }

            var open = ToDouble(parts[1]);
            var high = ToDouble(parts[2]);
            var low = ToDouble(parts[3]);
            var close = ToDouble(parts[4]);
            var volume = ToDouble(parts[5]);

            if (open <= 0 || close <= 0 || high <= 0 || low <= 0 || high < low)
            {
                continue;
            }

            result.Add(new Bar(date.Date, open, high, low, close, volume));
        }

        return result;
    }

    private static double ToDouble(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : 0d;

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) StockLab/1.0");
        client.DefaultRequestHeaders.TryAddWithoutValidation("Referer", "https://stockpage.10jqka.com.cn/");
        return client;
    }

    /// <summary>同花顺 JSONP 负载。</summary>
    internal sealed record ThsPayload(string? Name, string Data);
}
