// ********************************************
//  ClassName：       EastmoneyMoneyFlowSource.cs
//  CreateTime：      2026-11-30  23:24
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-01  03:50
//  UpdateAuthor：    DeepSeek
// ********************************************

using System.Globalization;
using System.Text.Json;
using StockLab.Core.Models;

namespace StockLab.Core.Data.Realtime;

/// <summary>
/// 东方财富资金流向（日线）：主力 / 大单 / 超大单 / 中单 / 小单的净流入与占比。
/// <para>
/// 接口：push2his.eastmoney.com/api/qt/stock/fflow/daykline/get。
/// 每行字段顺序：日期, 主力净流入, 小单, 中单, 大单, 超大单,
/// 主力净占比, 小单占比, 中单占比, 大单占比, 超大单占比, 收盘价, 涨跌幅, ...
/// </para>
/// </summary>
public sealed class EastmoneyMoneyFlowSource
{
    private static readonly HttpClient Http = CreateHttpClient();

    public string Name => "东方财富";

    /// <summary>拉取最近 <paramref name="days"/> 个交易日的资金流向。</summary>
    public async Task<MoneyFlowSeries?> FetchAsync(SymbolInfo symbol, int days = 120, CancellationToken cancellationToken = default)
    {
        var limit = Math.Clamp(days, 20, 500);
        var url = "https://push2his.eastmoney.com/api/qt/stock/fflow/daykline/get"
                  + $"?lmt={limit}&klt=101&secid={symbol.EastmoneySecId}"
                  + "&fields1=f1,f2,f3,f7"
                  + "&fields2=f51,f52,f53,f54,f55,f56,f57,f58,f59,f60,f61,f62,f63,f64,f65";

        try
        {
            var json = await Http.GetStringAsync(url, cancellationToken).ConfigureAwait(false);
            return Parse(json, symbol);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>解析资金流向报文。</summary>
    internal static MoneyFlowSeries? Parse(string json, SymbolInfo symbol)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return ParseCore(json, symbol);
        }
        catch (Exception)
        {
            return null;
        }
    }

    private static MoneyFlowSeries? ParseCore(string json, SymbolInfo symbol)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("data", out var data)
            || data.ValueKind != JsonValueKind.Object
            || !data.TryGetProperty("klines", out var klines)
            || klines.ValueKind != JsonValueKind.Array)
        {
            return null;
        }

        var name = data.TryGetProperty("name", out var nameNode) && nameNode.ValueKind == JsonValueKind.String
            ? nameNode.GetString() ?? symbol.Code
            : symbol.Code;

        var points = new List<MoneyFlowPoint>(klines.GetArrayLength());

        foreach (var item in klines.EnumerateArray())
        {
            var text = item.GetString();
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            var parts = text.Split(',');
            if (parts.Length < 13
                || !DateTime.TryParse(parts[0], CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
            {
                continue;
            }

            points.Add(new MoneyFlowPoint
            {
                Date = date.Date,
                MainNet = ToDouble(parts[1]),
                SmallNet = ToDouble(parts[2]),
                MediumNet = ToDouble(parts[3]),
                LargeNet = ToDouble(parts[4]),
                SuperNet = ToDouble(parts[5]),
                MainPct = ToDouble(parts[6]),
                Close = ToDouble(parts[11]),
                ChangeRate = ToDouble(parts[12]),
            });
        }

        if (points.Count == 0)
        {
            return null;
        }

        return new MoneyFlowSeries
        {
            Symbol = symbol.TencentId,
            Name = name!,
            Points = points.OrderBy(p => p.Date).ToList(),
            SourceName = "东方财富",
        };
    }

    private static double ToDouble(string text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) ? value : 0d;

    private static HttpClient CreateHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(12) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) StockLab/1.0");
        client.DefaultRequestHeaders.TryAddWithoutValidation("Referer", "https://quote.eastmoney.com/");
        return client;
    }
}
