// ********************************************
//  ClassName：       MarketOverviewService.cs
//  CreateTime：      2026-12-02  15:45
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-02  15:50
//  UpdateAuthor：    DeepSeek
//  ********************************************

using System.Globalization;
using System.Text.Json.Nodes;
using StockLab.Core.Models;
using System.Text;

namespace StockLab.Core.Services;

/// <summary>指数一行。</summary>
public sealed record IndexQuote(string Name, string Code, double Price, double ChangePercent, double Amount);

/// <summary>个股换手 / 量比。</summary>
public sealed record TurnoverInfo(string Symbol, double TurnoverRate, double VolumeRatio);

/// <summary>大盘环境：指数、两市成交额、板块强弱、涨停与断板。</summary>
public sealed class MarketOverview
{
    /// <summary>指数列表。</summary>
    public IReadOnlyList<IndexQuote> Indices { get; init; } = Array.Empty<IndexQuote>();

    /// <summary>两市成交额（元）。</summary>
    public double TotalAmount { get; init; }

    /// <summary>上涨板块数。</summary>
    public int SectorUp { get; init; }

    /// <summary>下跌板块数。</summary>
    public int SectorDown { get; init; }

    /// <summary>领涨板块（前几条）。</summary>
    public IReadOnlyList<SectorQuote> TopSectors { get; init; } = Array.Empty<SectorQuote>();

    /// <summary>涨停家数。</summary>
    public int LimitUp { get; init; }

    /// <summary>炸板（断板）家数。</summary>
    public int LimitFailed { get; init; }

    /// <summary>最高连板。</summary>
    public int MaxBoards { get; init; }
}

/// <summary>
/// 给 AI 补充「量化视角」的数据：指数与量能、板块强弱、涨停梯队、个股换手率与量比。
/// 数据源：腾讯行情（指数）+ 东方财富（换手、量比）。
/// </summary>
public sealed class MarketOverviewService
{
    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var handler = new HttpClientHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.GZip
                | System.Net.DecompressionMethods.Deflate
                | System.Net.DecompressionMethods.Brotli,
        };

        var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(8) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) StockLab/1.0");
        client.DefaultRequestHeaders.TryAddWithoutValidation("Referer", "https://gu.qq.com/");
        return client;
    }

    /// <summary>
    /// 按字节读取再按 UTF-8 解码：腾讯行情返回的 Content-Type 里 charset 不合法，
    /// 直接用 GetStringAsync 会抛 InvalidOperationException（导致指数一直取不到）。
    /// </summary>
    private static async Task<string> GetUtf8TextAsync(string url, CancellationToken cancellationToken)
    {
        using var response = await Http.GetAsync(url, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var bytes = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
        return Encoding.UTF8.GetString(bytes);
    }

    /// <summary>取指数（上证 / 深成 / 创业板 / 科创50 / 深证综指）。</summary>
    public async Task<IReadOnlyList<IndexQuote>> FetchIndicesAsync(CancellationToken cancellationToken = default)
    {
        const string ids = "sh000001,sz399001,sz399006,sh000688,sz399106";

        try
        {
            var text = await GetUtf8TextAsync($"https://sqt.gtimg.cn/utf8/q={ids}", cancellationToken).ConfigureAwait(false);
            return ParseIndices(text);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            System.Console.WriteLine("[idx] fetch failed: " + ex.GetType().Name + " " + ex.Message);
            return Array.Empty<IndexQuote>();
        }
    }

    /// <summary>解析腾讯指数返回。</summary>
    public static IReadOnlyList<IndexQuote> ParseIndices(string text)
    {
        var list = new List<IndexQuote>();

        foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = line.IndexOf('=');
            if (equals <= 0)
            {
                continue;
            }

            var payload = line[(equals + 1)..].Trim(' ', '"', ';');
            var fields = payload.Split('~');
            if (fields.Length < 38)
            {
                continue;
            }

            var name = fields[1].Trim();
            var price = ToDouble(fields[3]);
            var prev = ToDouble(fields[4]);
            if (price <= 0 || prev <= 0)
            {
                continue;
            }

            // 指数成交额在 37 字段（万元）
            var amountWan = ToDouble(fields[37]);

            list.Add(new IndexQuote(
                name,
                fields[2],
                price,
                (price - prev) / prev * 100d,
                amountWan * 10000d));
        }

        return list;
    }

    /// <summary>
    /// 批量取个股换手率与量比。走腾讯行情（38=换手率%，49=量比），
    /// 避免依赖东财 push2 接口（该接口偶发限流）。
    /// </summary>
    public async Task<IReadOnlyDictionary<string, TurnoverInfo>> FetchTurnoverAsync(
        IReadOnlyList<string> tencentIds,
        CancellationToken cancellationToken = default)
    {
        var result = new Dictionary<string, TurnoverInfo>(StringComparer.OrdinalIgnoreCase);
        if (tencentIds.Count == 0)
        {
            return result;
        }

        var ids = string.Join(",", tencentIds.Where(i => i.Length > 3).Distinct(StringComparer.OrdinalIgnoreCase));

        try
        {
            var text = await GetUtf8TextAsync($"https://sqt.gtimg.cn/utf8/q={ids}", cancellationToken).ConfigureAwait(false);

            foreach (var line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
            {
                var equals = line.IndexOf('=');
                if (equals <= 0)
                {
                    continue;
                }

                var head = line[..equals].Trim();
                var symbol = head.StartsWith("v_", StringComparison.OrdinalIgnoreCase) ? head[2..] : head;
                var fields = line[(equals + 1)..].Trim(' ', '"', ';').Split('~');
                if (fields.Length < 50)
                {
                    continue;
                }

                result[symbol] = new TurnoverInfo(symbol, ToDouble(fields[38]), ToDouble(fields[49]));
            }

            return result;
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            return result;
        }
    }
    private static double ToDouble(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<double>(out var number)
            ? number
            : double.TryParse(node?.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed)
                ? parsed
                : 0d;

    private static double ToDouble(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : 0d;
}
