// ********************************************
//  ClassName：       CsvBarLoader.cs
//  CreateTime：      2026-11-30  16:44
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  16:45
//  UpdateAuthor：    DeepSeek
// ********************************************

using System.Globalization;
using StockLab.Core.Models;

namespace StockLab.Core.Data;

/// <summary>
/// 本地 CSV 行情解析：支持逗号 / 分号 / 制表符分隔，支持带表头或纯数值，
/// 列顺序兼容「日期, 开, 高, 低, 收, 量」（东方财富导出）与「日期, 开, 收, 高, 低, 量」（腾讯导出）。
/// </summary>
public static class CsvBarLoader
{
    private static readonly string[] DateKeys = { "date", "日期", "时间", "trade_date", "datetime" };

    private static readonly string[] OpenKeys = { "open", "开盘", "开盘价", "开" };

    private static readonly string[] HighKeys = { "high", "最高", "最高价", "高" };

    private static readonly string[] LowKeys = { "low", "最低", "最低价", "低" };

    private static readonly string[] CloseKeys = { "close", "收盘", "收盘价", "收" };

    private static readonly string[] VolumeKeys = { "volume", "vol", "成交量", "量" };

    /// <summary>
    /// 解析 CSV 文本。解析失败时返回 false，并通过 <paramref name="error"/> 给出原因。
    /// </summary>
    public static bool TryLoad(string text, out IReadOnlyList<Bar> bars, out string error)
    {
        bars = Array.Empty<Bar>();
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(text))
        {
            error = "CSV 内容为空。";
            return false;
        }

        var lines = text.Replace("\r\n", "\n").Replace('\r', '\n')
            .Split('\n', StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length < 2)
        {
            error = "CSV 至少需要表头和一行数据。";
            return false;
        }

        var separator = DetectSeparator(lines[0]);
        var header = lines[0].Split(separator).Select(x => x.Trim().Trim('"').ToLowerInvariant()).ToArray();

        var hasHeader = header.Any(h => DateKeys.Contains(h) || CloseKeys.Contains(h));
        var map = hasHeader ? BuildColumnMap(header) : DefaultColumnMap(separator);

        var result = new List<Bar>(lines.Length);
        var startIndex = hasHeader ? 1 : 0;

        for (var i = startIndex; i < lines.Length; i++)
        {
            var parts = lines[i].Split(separator);
            if (parts.Length < 5)
            {
                continue;
            }

            if (!TryParseDate(parts[map["date"]], out var date))
            {
                continue;
            }

            var open = ToDouble(parts[map["open"]]);
            var high = ToDouble(parts[map["high"]]);
            var low = ToDouble(parts[map["low"]]);
            var close = ToDouble(parts[map["close"]]);
            var volumeIndex = map["volume"];
            var volume = volumeIndex >= 0 && parts.Length > volumeIndex ? ToDouble(parts[volumeIndex]) : 0d;

            if (open <= 0 || close <= 0 || high <= 0 || low <= 0)
            {
                continue;
            }

            result.Add(new Bar(date, open, Math.Max(high, Math.Max(open, close)), Math.Min(low, Math.Min(open, close)), close, volume));
        }

        if (result.Count == 0)
        {
            error = "未解析出有效行情，请检查列顺序是否为「日期, 开盘, 最高, 最低, 收盘, 成交量」。";
            return false;
        }

        bars = result
            .GroupBy(b => b.Date)
            .Select(g => g.First())
            .OrderBy(b => b.Date)
            .ToList();

        return true;
    }

    private static char DetectSeparator(string headerLine)
    {
        if (headerLine.Contains('\t')) return '\t';
        if (headerLine.Contains(';')) return ';';
        return ',';
    }

    private static Dictionary<string, int> BuildColumnMap(string[] header)
    {
        var map = new Dictionary<string, int>();
        for (var i = 0; i < header.Length; i++)
        {
            map[header[i]] = i;
        }

        return new Dictionary<string, int>
        {
            ["date"] = Find(map, DateKeys, 0),
            ["open"] = Find(map, OpenKeys, 1),
            ["high"] = Find(map, HighKeys, 2),
            ["low"] = Find(map, LowKeys, 3),
            ["close"] = Find(map, CloseKeys, 4),
            ["volume"] = Find(map, VolumeKeys, -1),
        };
    }

    private static Dictionary<string, int> DefaultColumnMap(char separator) => new()
    {
        ["date"] = 0,
        ["open"] = 1,
        ["high"] = 2,
        ["low"] = 3,
        ["close"] = 4,
        ["volume"] = 5,
    };

    private static int Find(Dictionary<string, int> map, string[] keys, int fallback)
    {
        foreach (var key in keys)
        {
            if (map.TryGetValue(key, out var index))
            {
                return index;
            }
        }

        return fallback;
    }

    private static bool TryParseDate(string text, out DateTime date)
    {
        text = text.Trim().Trim('"');
        var formats = new[]
        {
            "yyyy-MM-dd", "yyyy/MM/dd", "yyyyMMdd", "yyyy-MM-dd HH:mm:ss", "yyyy/MM/dd HH:mm",
            "MM/dd/yyyy", "yyyy-M-d",
        };

        return DateTime.TryParseExact(text, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date)
               || DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
    }

    private static double ToDouble(string text)
    {
        text = text.Trim().Trim('"').Replace(",", string.Empty);
        if (double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
        {
            return value;
        }

        // 兼容「1.23万」「1.5亿」这类导出格式
        if (text.EndsWith('万'))
        {
            return double.TryParse(text[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var wan) ? wan * 10000 : 0d;
        }

        if (text.EndsWith('亿'))
        {
            return double.TryParse(text[..^1], NumberStyles.Float, CultureInfo.InvariantCulture, out var yi) ? yi * 100000000 : 0d;
        }

        return 0d;
    }
}
