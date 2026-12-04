// ********************************************
//  ClassName：       TencentRealtimeSource.cs
//  CreateTime：      2026-11-30  21:02
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-01  01:22
//  UpdateAuthor：    DeepSeek
//  ********************************************

using System.Globalization;
using System.Text;
using StockLab.Core.Models;

namespace StockLab.Core.Data.Realtime;

/// <summary>
/// 腾讯实时行情源（备选）：<c>sqt.gtimg.cn/utf8/q=sh600519,sz000001</c>。
/// <para>返回 <c>v_sh600519="1~名称~代码~现价~昨收~今开~成交量(手)~…~时间~涨跌~涨跌%~最高~最低~…";</c>，
/// 用 <c>~</c> 分隔，字段位置固定，解析见 <see cref="ParseLine"/>。</para>
/// </summary>
public sealed class TencentRealtimeSource : IRealtimeQuoteSource
{
    private const int MaxBatch = 50;

    /// <summary>现价字段下标。</summary>
    internal const int IndexPrice = 3;

    /// <summary>昨收字段下标。</summary>
    internal const int IndexPrevClose = 4;

    /// <summary>今开字段下标。</summary>
    internal const int IndexOpen = 5;

    /// <summary>成交量（手）字段下标。</summary>
    internal const int IndexVolume = 6;

    /// <summary>行情时间字段下标。</summary>
    internal const int IndexTime = 30;

    /// <summary>涨跌额字段下标。</summary>
    internal const int IndexChange = 31;

    /// <summary>涨跌幅（%）字段下标。</summary>
    internal const int IndexChangePercent = 32;

    /// <summary>最高价字段下标。</summary>
    internal const int IndexHigh = 33;

    /// <summary>最低价字段下标。</summary>
    internal const int IndexLow = 34;

    private static readonly HttpClient Http = CreateHttpClient();

    public string Id => "tencent-realtime";

    public string Name => "腾讯财经";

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

            var ids = string.Join(",", chunk.Select(s => s.TencentId));
            var url = $"https://sqt.gtimg.cn/utf8/q={ids}";

            try
            {
                var bytes = await Http.GetByteArrayAsync(url, cancellationToken).ConfigureAwait(false);
                var text = Encoding.UTF8.GetString(bytes);
                quotes = Parse(text, symbols, quotes);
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
            Error = quotes.Count == 0 ? error ?? "腾讯财经未返回有效报价" : null,
        };
    }

    /// <summary>解析整段返回文本，把有效行并入 <paramref name="target"/>。</summary>
    internal static Dictionary<string, RealtimeQuote> Parse(
        string text,
        IReadOnlyList<SymbolInfo> symbols,
        Dictionary<string, RealtimeQuote>? target = null)
    {
        var quotes = target ?? new Dictionary<string, RealtimeQuote>(StringComparer.OrdinalIgnoreCase);
        var byTencentId = symbols.ToDictionary(s => s.TencentId, s => s, StringComparer.OrdinalIgnoreCase);

        foreach (var line in text.Split('\n'))
        {
            var trimmed = line.Trim();
            var equals = trimmed.IndexOf('=');
            if (equals <= 0)
            {
                continue;
            }

            var head = trimmed[..equals].Trim();
            var varName = head.StartsWith("v_", StringComparison.OrdinalIgnoreCase) ? head[2..] : head;
            if (!byTencentId.TryGetValue(varName, out var symbol))
            {
                continue;
            }

            var payload = trimmed[(equals + 1)..].Trim().TrimEnd(';').Trim('"');
            var quote = ParseLine(symbol, payload);
            if (quote is not null)
            {
                quotes[symbol.TencentId] = quote;
            }
        }

        return quotes;
    }

    /// <summary>解析单行 <c>~</c> 分隔的报价字段。</summary>
    internal static RealtimeQuote? ParseLine(SymbolInfo symbol, string payload)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            return null;
        }

        var fields = payload.Split('~');
        if (fields.Length <= IndexLow)
        {
            return null;
        }

        var price = ToDouble(fields[IndexPrice]);
        if (price <= 0)
        {
            return null;
        }

        var time = ParseTime(fields[IndexTime]);
        var name = fields.Length > 1 ? fields[1].Trim() : symbol.Code;

        return new RealtimeQuote
        {
            Symbol = symbol.TencentId,
            Name = string.IsNullOrWhiteSpace(name) ? symbol.Code : name,
            Price = price,
            PrevClose = ToDouble(fields[IndexPrevClose]),
            Open = ToDouble(fields[IndexOpen]),
            High = ToDouble(fields[IndexHigh]),
            Low = ToDouble(fields[IndexLow]),
            Volume = ToDouble(fields[IndexVolume]),
            Time = time,
            SourceName = "腾讯财经",
            OuterVolume = ToDouble(fields.Length > 7 ? fields[7] : "0"),
            InnerVolume = ToDouble(fields.Length > 8 ? fields[8] : "0"),
            TurnoverRate = ToDouble(fields.Length > 38 ? fields[38] : "0"),
            Amplitude = ToDouble(fields.Length > 43 ? fields[43] : "0"),
            FloatMarketCap = ToDouble(fields.Length > 44 ? fields[44] : "0") * 1e8,
            LimitUp = ToDouble(fields.Length > 47 ? fields[47] : "0"),
            LimitDown = ToDouble(fields.Length > 48 ? fields[48] : "0"),
            VolumeRatio = ToDouble(fields.Length > 49 ? fields[49] : "0"),
            Bids = ReadBook(fields, 9),
            Asks = ReadBook(fields, 19),
        };
    }

    /// <summary>读取五档盘口：价格与量交替，从 <paramref name="start"/> 开始。</summary>
    private static List<BookLevel> ReadBook(string[] fields, int start)
    {
        var levels = new List<BookLevel>(5);
        for (var i = 0; i < 5; i++)
        {
            var priceIndex = start + i * 2;
            if (priceIndex + 1 >= fields.Length)
            {
                break;
            }

            var price = ToDouble(fields[priceIndex]);
            var volume = ToDouble(fields[priceIndex + 1]);
            if (price <= 0)
            {
                continue;
            }

            levels.Add(new BookLevel(price, volume));
        }

        return levels;
    }

    private static DateTime ParseTime(string text)
    {
        if (text.Length >= 14
            && DateTime.TryParseExact(text[..14], "yyyyMMddHHmmss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var exact))
        {
            return exact;
        }

        return DateTime.Now;
    }

    private static double ToDouble(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : 0d;

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) StockLab/1.0");
        client.DefaultRequestHeaders.TryAddWithoutValidation("Referer", "https://gu.qq.com/");
        return client;
    }
}
