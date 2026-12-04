// ********************************************
//  ClassName：       HoldingImportParser.cs
//  CreateTime：      2026-12-04  11:05
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-04  11:10
//  UpdateAuthor：    DeepSeek
//  ********************************************

using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace StockLab.Core.Services;

/// <summary>从截图里识别出的一条持仓。</summary>
public sealed record ImportedHolding(string Symbol, string Name, double Cost, double Shares);

/// <summary>
/// 解析模型返回的持仓 JSON。
/// 模型偶尔会带 ```json 围栏、中文键名、或把数量写成 “1,000”，这里都做兼容。
/// </summary>
public static class HoldingImportParser
{
    /// <summary>给模型的提示词：要求只输出 JSON 数组。</summary>
    public const string Prompt =
        "这是一张券商/行情软件的持仓截图。请识别其中的持仓列表，按每只股票输出。\n" +
        "只输出 JSON 数组，不要任何解释、不要 markdown 围栏。格式：\n" +
        "[{\"code\":\"600519\",\"name\":\"贵州茅台\",\"cost\":1420.00,\"shares\":200}]\n" +
        "要求：code 为 6 位数字代码；cost 为成本价（数字）；shares 为持仓数量（股，数字，去掉千分位）；" +
        "识别不到的字段用 null；如果没有识别出任何持仓，输出 []。";

    /// <summary>解析返回文本。</summary>
    public static IReadOnlyList<ImportedHolding> Parse(string? text)
    {
        var json = ExtractJsonArray(text);
        if (json is null)
        {
            return Array.Empty<ImportedHolding>();
        }

        try
        {
            var node = JsonNode.Parse(json);
            if (node is not JsonArray array)
            {
                return Array.Empty<ImportedHolding>();
            }

            var list = new List<ImportedHolding>(array.Count);
            foreach (var item in array)
            {
                if (item is not JsonObject record)
                {
                    continue;
                }

                var code = Text(record, "code", "symbol", "代码", "股票代码");
                var name = Text(record, "name", "名称", "股票名称") ?? string.Empty;
                var cost = Number(record, "cost", "costPrice", "成本", "成本价");
                var shares = Number(record, "shares", "quantity", "qty", "数量", "持仓数量");

                if (code.Length == 0 || cost <= 0 || shares <= 0)
                {
                    continue;
                }

                list.Add(new ImportedHolding(code, name, cost, shares));
            }

            return list;
        }
        catch (JsonException)
        {
            return Array.Empty<ImportedHolding>();
        }
    }

    /// <summary>从可能带围栏/解释的文本里截出 JSON 数组。</summary>
    public static string? ExtractJsonArray(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var body = text.Trim();

        // 去掉 ```json ... ``` 围栏
        var fence = Regex.Match(body, "```(?:json)?\\s*(.+?)```", RegexOptions.Singleline | RegexOptions.IgnoreCase);
        if (fence.Success)
        {
            body = fence.Groups[1].Value.Trim();
        }

        var start = body.IndexOf('[');
        var end = body.LastIndexOf(']');
        return start >= 0 && end > start ? body[start..(end + 1)] : null;
    }

    private static string Text(JsonObject record, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (record.TryGetPropertyValue(key, out var node) && node is JsonValue value)
            {
                var text = value.ToString().Trim();
                if (text.Length > 0 && text != "null")
                {
                    return text.Trim('"', ' ');
                }
            }
        }

        return string.Empty;
    }

    private static double Number(JsonObject record, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (!record.TryGetPropertyValue(key, out var node) || node is not JsonValue value)
            {
                continue;
            }

            if (value.TryGetValue<double>(out var number))
            {
                return number;
            }

            var text = value.ToString().Replace(",", string.Empty).Replace("股", string.Empty).Trim();
            if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed))
            {
                return parsed;
            }
        }

        return 0d;
    }
}
