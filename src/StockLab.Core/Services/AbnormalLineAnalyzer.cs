// ********************************************
//  ClassName：       AbnormalLineAnalyzer.cs
//  CreateTime：      2026-12-04  15:25
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-04  15:34
//  UpdateAuthor：    DeepSeek
//  ********************************************

using StockLab.Core.Models;

namespace StockLab.Core.Services;

/// <summary>某一交易日的异动线（移动窗口）。</summary>
public sealed record AbnormalRow(
    int Day,
    DateTime Date,
    double Line10,
    double Need10Percent,
    double Line30,
    double Need30Percent,
    bool Hit10,
    bool Hit30)
{
    /// <summary>该日 10 日规则是否已触发。</summary>
    public bool IsHit => Hit10 || Hit30;
}

/// <summary>某个 T+ 交易日的异动空间（按滚动窗口约束算出的可涨空间）。</summary>
public sealed record AbnormalSpaceDay(
    int Day,
    DateTime Date,
    double RulePrice,
    double Line10,
    double Line30,
    double SpacePoints,
    double SpacePercent,
    string RuleText,
    bool IsHit);

/// <summary>
/// 过去 30 个交易日 → 未来 10 个交易日的异动空间推演结果。
/// <para>
/// <see cref="MaxSpacePoints"/> 是 T+1..T+10 中「异动价 − 当前价」的最大值，
/// 即最多 10 个交易日内能够绕开异动约束的最大上涨点数；<see cref="MaxSpacePercent"/> 是同期百分比。
/// </para>
/// </summary>
public sealed record AbnormalSpaceAnalysis(
    double CurrentPrice,
    double Gain30Percent,
    double AvgDailyPercent,
    IReadOnlyList<AbnormalSpaceDay> Days,
    double MaxSpacePoints,
    double MaxSpacePercent,
    int MaxDay,
    DateTime MaxDate,
    bool HasMax,
    double CurrentRulePrice,
    bool IsNowHit,
    string RuleBasis)
{
    /// <summary>T+1 交易日。</summary>
    public AbnormalSpaceDay? NextDay => Days.Count > 0 ? Days[0] : null;
}

/// <summary>
/// 严重异常波动「异动线」：按交易所的**移动窗口**口径计算，
/// 而不是从今天起往后累加。
///
/// 规则（沪深主板，创业板/科创板阈值不同）：
/// - 连续 10 个交易日累计涨幅达到 +100%（收盘价口径，忽略指数偏离）
/// - 连续 30 个交易日累计涨幅达到 +200%
///
/// 因此「今天」的异动线 = 10 个交易日前的收盘价 × 2；
/// 「明天」的窗口整体前移一天 → = 9 个交易日前的收盘价 × 2。
/// </summary>
public static class AbnormalLineAnalyzer
{
    /// <summary>主板：10 日累计 100%。</summary>
    public const double MainShortThreshold = 100d;

    /// <summary>主板：30 日累计 200%。</summary>
    public const double MainLongThreshold = 200d;

    /// <summary>创业板/科创板：10 日累计 150%。</summary>
    public const double GrowthShortThreshold = 150d;

    /// <summary>创业板/科创板：30 日累计 300%。</summary>
    public const double GrowthLongThreshold = 300d;

    /// <summary>取 10 日 / 30 日阈值。</summary>
    public static (double Short, double Long) Thresholds(string symbol)
    {
        var code = LimitUpAnalyzer.ExtractCode(symbol);
        var growth = code.StartsWith("30", StringComparison.Ordinal)
            || code.StartsWith("68", StringComparison.Ordinal);

        return growth
            ? (GrowthShortThreshold, GrowthLongThreshold)
            : (MainShortThreshold, MainLongThreshold);
    }

    /// <summary>
    /// 按移动窗口推演未来 <paramref name="days"/> 个交易日的异动线。
    /// </summary>
    /// <param name="bars">日线（升序，最后一条为今天或最近交易日）。</param>
    /// <param name="currentPrice">现价（用于算"还需涨多少"）。</param>
    /// <param name="symbol">标的代码（决定阈值）。</param>
    /// <param name="days">往后推几天（含今天）。</param>
    /// <param name="today">今天日期。</param>
    public static IReadOnlyList<AbnormalRow> Analyze(
        IReadOnlyList<Bar> bars,
        double currentPrice,
        string symbol,
        int days = 10,
        DateTime? today = null)
    {
        var rows = new List<AbnormalRow>();
        if (bars.Count < 2)
        {
            return rows;
        }

        var (shortThreshold, longThreshold) = Thresholds(symbol);
        var shortFactor = 1d + shortThreshold / 100d;
        var longFactor = 1d + longThreshold / 100d;
        var reference = currentPrice > 0 ? currentPrice : bars[^1].Close;
        var date = today ?? bars[^1].Date;

        for (var i = 0; i <= Math.Max(0, days); i++)
        {
            var day = date.AddDays(0);
            var line10 = 0d;
            var line30 = 0d;

            // 窗口起点：i = 0 时是「10 个交易日前的收盘」，每往后一天整体前移一根
            var idx10 = bars.Count - 1 - 10 + i;
            if (idx10 >= 0)
            {
                line10 = Math.Round(bars[idx10].Close * shortFactor, 2, MidpointRounding.AwayFromZero);
            }

            var idx30 = bars.Count - 1 - 30 + i;
            if (idx30 >= 0)
            {
                line30 = Math.Round(bars[idx30].Close * longFactor, 2, MidpointRounding.AwayFromZero);
            }

            var need10 = line10 > 0 && reference > 0 ? (line10 / reference - 1d) * 100d : 0d;
            var need30 = line30 > 0 && reference > 0 ? (line30 / reference - 1d) * 100d : 0d;

            rows.Add(new AbnormalRow(
                i,
                NextTradingDay(date, i),
                line10,
                Math.Round(need10, 2),
                line30,
                Math.Round(need30, 2),
                line10 > 0 && reference >= line10,
                line30 > 0 && reference >= line30));
        }

        return rows;
    }

    /// <summary>
    /// 根据过去 30 个交易日的真实收盘序列，逐日推演 T+1..T+10 的异动空间。
    /// <para>
    /// 交易所规则：连续 10 日累计涨幅达到 Short 阈值、连续 30 日达到 Long 阈值时触发的价格，
    /// 取其中更低的一个作为当天的约束价（先触发者）。窗口每过一天整体前移一根，
    /// 因此 T+10 之前只需要历史/今天的数据，不需要假设未来价格。
    /// </para>
    /// </summary>
    /// <param name="bars">日线（升序，最后一条为今天或最近交易日）。</param>
    /// <param name="currentPrice">当前价（盘中可用实时价；0 时回退到最近收盘）。</param>
    /// <param name="symbol">标的代码，用于决定板块阈值。</param>
    /// <param name="days">推演未来交易日数，默认 10。</param>
    /// <param name="today">起点日期，默认最后一根日线的日期。</param>
    public static AbnormalSpaceAnalysis AnalyzeSpace(
        IReadOnlyList<Bar> bars,
        double currentPrice,
        string symbol,
        int days = 10,
        DateTime? today = null)
    {
        var dayCount = Math.Clamp(days, 1, 10);
        var (shortThreshold, longThreshold) = Thresholds(symbol);
        var ruleBasis = $"10日+{shortThreshold:0}% / 30日+{longThreshold:0}%";
        var reference = currentPrice > 0 ? currentPrice : bars.Count > 0 ? bars[^1].Close : 0d;

        if (bars.Count < 11 || reference <= 0)
        {
            return new AbnormalSpaceAnalysis(
                reference,
                0d,
                0d,
                Array.Empty<AbnormalSpaceDay>(),
                0d,
                0d,
                0,
                today ?? (bars.Count > 0 ? bars[^1].Date : default),
                false,
                0d,
                false,
                ruleBasis);
        }

        var shortFactor = 1d + shortThreshold / 100d;
        var longFactor = 1d + longThreshold / 100d;
        var start = today ?? bars[^1].Date;
        var n = bars.Count;

        double CurrentRulePrice()
        {
            var price10 = n - 11 >= 0 ? Math.Round(bars[n - 11].Close * shortFactor, 2, MidpointRounding.AwayFromZero) : 0d;
            var price30 = n - 31 >= 0 ? Math.Round(bars[n - 31].Close * longFactor, 2, MidpointRounding.AwayFromZero) : 0d;
            return LowestPositive(price10, price30);
        }

        var currentRule = CurrentRulePrice();
        var rows = new List<AbnormalSpaceDay>(dayCount);
        for (var t = 1; t <= dayCount; t++)
        {
            var idx10 = n - 11 + t;
            var idx30 = n - 31 + t;
            var line10 = idx10 >= 0 && idx10 < n
                ? Math.Round(bars[idx10].Close * shortFactor, 2, MidpointRounding.AwayFromZero)
                : 0d;
            var line30 = idx30 >= 0 && idx30 < n
                ? Math.Round(bars[idx30].Close * longFactor, 2, MidpointRounding.AwayFromZero)
                : 0d;

            var rulePrice = LowestPositive(line10, line30);
            var ruleText = rulePrice <= 0
                ? "—"
                : line30 > 0 && (line10 <= 0 || line30 <= line10)
                    ? $"30日+{longThreshold:0}%"
                    : $"10日+{shortThreshold:0}%";

            var points = rulePrice > 0 ? Math.Max(0d, rulePrice - reference) : 0d;
            var percent = rulePrice > 0 && reference > 0
                ? Math.Max(0d, (rulePrice / reference - 1d) * 100d)
                : 0d;

            rows.Add(new AbnormalSpaceDay(
                t,
                NextTradingDay(start, t),
                rulePrice,
                line10,
                line30,
                Math.Round(points, 2, MidpointRounding.AwayFromZero),
                Math.Round(percent, 2, MidpointRounding.AwayFromZero),
                ruleText,
                rulePrice > 0 && reference >= rulePrice));
        }

        var best = rows
            .Where(r => r.RulePrice > 0)
            .OrderByDescending(r => r.SpacePoints)
            .ThenBy(r => r.Day)
            .FirstOrDefault();

        // 过去 30 个交易日的实际涨跌，仅用于展示背景，不参与规则价的计算。
        var gain30 = 0d;
        var avgDaily = 0d;
        if (n >= 31 && bars[n - 31].Close > 0)
        {
            var ratio = bars[^1].Close / bars[n - 31].Close;
            gain30 = (ratio - 1d) * 100d;
            if (ratio > 0)
            {
                avgDaily = (Math.Pow(ratio, 1d / 30d) - 1d) * 100d;
            }
        }

        return new AbnormalSpaceAnalysis(
            reference,
            Math.Round(gain30, 2, MidpointRounding.AwayFromZero),
            Math.Round(avgDaily, 2, MidpointRounding.AwayFromZero),
            rows,
            best?.SpacePoints ?? 0d,
            best?.SpacePercent ?? 0d,
            best?.Day ?? 0,
            best?.Date ?? start,
            best is not null,
            currentRule,
            currentRule > 0 && reference >= currentRule,
            ruleBasis);
    }

    private static double LowestPositive(double a, double b)
    {
        if (a > 0 && b > 0)
        {
            return Math.Min(a, b);
        }

        return a > 0 ? a : b;
    }

    /// <summary>第 n 个交易日（跳过周末，不含节假日日历）。</summary>
    public static DateTime NextTradingDay(DateTime date, int n)
    {
        var result = date;
        for (var i = 0; i < n; i++)
        {
            result = LimitUpAnalyzer.NextTradingDay(result);
        }

        return result;
    }
}
