// ********************************************
//  ClassName：       RealtimeModels.cs
//  CreateTime：      2026-11-30  20:55
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-01  01:10
//  UpdateAuthor：    DeepSeek
// ********************************************

namespace StockLab.Core.Models;

/// <summary>一条实时行情快照（盘中最新价）。</summary>
public sealed class RealtimeQuote
{
    /// <summary>统一代码，如 sh600519。</summary>
    public string Symbol { get; init; } = string.Empty;

    /// <summary>标的名称。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>最新价。</summary>
    public double Price { get; init; }

    /// <summary>昨收价。</summary>
    public double PrevClose { get; init; }

    /// <summary>今开价。</summary>
    public double Open { get; init; }

    /// <summary>最高价。</summary>
    public double High { get; init; }

    /// <summary>最低价。</summary>
    public double Low { get; init; }

    /// <summary>成交量（手）。</summary>
    public double Volume { get; init; }

    /// <summary>成交额（元）。</summary>
    public double Amount { get; init; }

    /// <summary>行情时间。</summary>
    public DateTime Time { get; init; }

    /// <summary>数据来源名称。</summary>
    public string SourceName { get; init; } = string.Empty;

    /// <summary>涨跌额。</summary>
    public double Change => Price - PrevClose;

    /// <summary>涨跌幅（小数，0.0123 = +1.23%）。</summary>
    public double ChangeRate => PrevClose > 1e-9 ? Price / PrevClose - 1d : 0d;

    /// <summary>是否有效报价（价格与昨收都为正）。</summary>
    public bool IsValid => Price > 0d;
}

/// <summary>一次实时行情抓取的结果。</summary>
public sealed class RealtimeQuoteBatch
{
    /// <summary>按统一代码索引的报价。</summary>
    public IReadOnlyDictionary<string, RealtimeQuote> Quotes { get; init; } =
        new Dictionary<string, RealtimeQuote>(StringComparer.OrdinalIgnoreCase);

    /// <summary>实际命中的数据平台名称。</summary>
    public string SourceName { get; init; } = string.Empty;

    /// <summary>抓取时间。</summary>
    public DateTime FetchedAt { get; init; } = DateTime.Now;

    /// <summary>本次抓取耗时（毫秒）。</summary>
    public long LatencyMs { get; init; }

    /// <summary>失败原因（成功时为 null）。</summary>
    public string? Message { get; init; }

    /// <summary>是否拿到了至少一条有效报价。</summary>
    public bool HasQuotes => Quotes.Count > 0;
}

/// <summary>数据源的原始抓取结果。</summary>
public sealed class RealtimeQuoteFetch
{
    public IReadOnlyDictionary<string, RealtimeQuote> Quotes { get; init; } =
        new Dictionary<string, RealtimeQuote>(StringComparer.OrdinalIgnoreCase);

    public string? Error { get; init; }
}

/// <summary>日间监测的时段判断（不含节假日日历，仅按交易时段粗判）。</summary>
public static class TradingSession
{
    private static readonly TimeSpan MorningStart = new(9, 15, 0);

    private static readonly TimeSpan MorningEnd = new(11, 35, 0);

    private static readonly TimeSpan AfternoonStart = new(12, 55, 0);

    private static readonly TimeSpan AfternoonEnd = new(15, 5, 0);

    /// <summary>当前是否处于 A 股连续竞价时段（含集合竞价前后缓冲）。</summary>
    public static bool IsTradingTime(DateTime now)
    {
        if (now.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            return false;
        }

        var time = now.TimeOfDay;
        return (time >= MorningStart && time <= MorningEnd) || (time >= AfternoonStart && time <= AfternoonEnd);
    }

    /// <summary>给界面用的时段说明。</summary>
    public static string Describe(DateTime now)
    {
        if (now.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            return "休市（周末）";
        }

        var time = now.TimeOfDay;
        if (time < MorningStart)
        {
            return "未开盘";
        }

        if (time <= MorningEnd)
        {
            return "早盘交易中";
        }

        if (time < AfternoonStart)
        {
            return "午间休市";
        }

        return time <= AfternoonEnd ? "午盘交易中" : "已收盘";
    }
}
