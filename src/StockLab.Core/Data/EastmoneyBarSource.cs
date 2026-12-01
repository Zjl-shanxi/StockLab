// ********************************************
//  ClassName：       EastmoneyBarSource.cs
//  CreateTime：      2026-11-30  16:30
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  16:31
//  UpdateAuthor：    DeepSeek
// ********************************************

using System.Globalization;
using System.Text.Json;
using StockLab.Core.Models;

namespace StockLab.Core.Data;

/// <summary>
/// 东方财富日线数据源（前复权，fqt=1）。
/// <para>接口：push2his.eastmoney.com/api/qt/stock/kline/get，一次可返回整段区间。</para>
/// </summary>
public sealed class EastmoneyBarSource : IBarSource
{
    private static readonly HttpClient Http = CreateHttpClient();

    public string Name => "东方财富";

    public bool IsOffline => false;

    /// <inheritdoc />
    public async Task<BarSeries> GetDailyBarsAsync(SymbolInfo symbol, DateTime from, DateTime to, CancellationToken cancellationToken = default)
    {
        var url = "https://push2his.eastmoney.com/api/qt/stock/kline/get"
                  + $"?secid={symbol.EastmoneySecId}"
                  + "&fields1=f1,f2,f3,f4,f5,f6"
                  + "&fields2=f51,f52,f53,f54,f55,f56,f57,f58,f59,f60,f61"
                  + "&klt=101&fqt=1"
                  + $"&beg={from:yyyyMMdd}&end={to:yyyyMMdd}&lmt=1000000";

        using var doc = JsonDocument.Parse(await Http.GetStringAsync(url, cancellationToken).ConfigureAwait(false));
        if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object)
        {
            throw new InvalidOperationException($"东方财富未返回 {symbol.Code} 的数据，请确认代码是否正确。");
        }

        var name = data.TryGetProperty("name", out var nameNode) ? nameNode.GetString() : null;
        if (!data.TryGetProperty("klines", out var klines) || klines.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException("东方财富返回的日线为空。");
        }

        var bars = new List<Bar>(klines.GetArrayLength());
        foreach (var item in klines.EnumerateArray())
        {
            var text = item.GetString();
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            // 顺序：日期, 开, 收, 高, 低, 成交量, 成交额, 振幅, 涨跌幅, 涨跌额, 换手率
            var parts = text.Split(',');
            if (parts.Length < 6)
            {
                continue;
            }

            if (!DateTime.TryParse(parts[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            {
                continue;
            }

            var open = ToDouble(parts[1]);
            var close = ToDouble(parts[2]);
            var high = ToDouble(parts[3]);
            var low = ToDouble(parts[4]);
            var volume = ToDouble(parts[5]);

            if (open <= 0 || close <= 0 || high <= 0 || low <= 0)
            {
                continue;
            }

            bars.Add(new Bar(date.Date, open, Math.Max(high, Math.Max(open, close)), Math.Min(low, Math.Min(open, close)), close, volume));
        }

        if (bars.Count == 0)
        {
            throw new InvalidOperationException("东方财富返回的日线无法解析。");
        }

        return new BarSeries
        {
            Symbol = symbol.TencentId,
            Name = string.IsNullOrWhiteSpace(name) ? symbol.Code : name!,
            SourceName = Name,
            IsDemo = false,
            Bars = bars.OrderBy(b => b.Date).ToList(),
        };
    }

    private static double ToDouble(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : 0d;

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) StockLab/1.0");
        client.DefaultRequestHeaders.TryAddWithoutValidation("Referer", "https://quote.eastmoney.com/");
        return client;
    }
}
