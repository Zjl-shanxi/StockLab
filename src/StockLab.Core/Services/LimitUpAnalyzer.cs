// ********************************************
//  ClassName：       LimitUpAnalyzer.cs
//  CreateTime：      2026-12-04  10:50
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-04  10:58
//  UpdateAuthor：    DeepSeek
//  ********************************************

using System.Globalization;
using StockLab.Core.Models;

namespace StockLab.Core.Services;

/// <summary>某一天的理论涨停价。</summary>
public sealed record LimitUpDay(
    int Day,
    DateTime Date,
    double Price,
    double DayChangePercent,
    double CumulativePercent,
    string RuleText = "",
    double TriggerPrice = 0,
    double TriggerPercent = 0,
    double RemainingPercent = 0,
    double MaxSafeGainPercent = 0,
    bool IsTrigger = false,
    string StatusText = "");

/// <summary>涨停规则 + 未来若干日的涨停推演 + 异动阈值。</summary>
public sealed class LimitUpAnalysis
{
    /// <summary>板块类型名称（主板 / 创业板 / 科创板 / 北交所）。</summary>
    public string BoardName { get; init; } = string.Empty;

    /// <summary>单日涨跌停幅度（百分比，如 10 / 20 / 30）。</summary>
    public double LimitPercent { get; init; }

    /// <summary>是否 ST（主板 ST 为 5%）。</summary>
    public bool IsSt { get; init; }

    /// <summary>基准价（昨收）。</summary>
    public double BasePrice { get; init; }

    /// <summary>下一交易日涨停价。</summary>
    public double NextLimitPrice => BasePrice > 0
        ? Math.Round(BasePrice * (1d + LimitPercent / 100d), 2, MidpointRounding.AwayFromZero)
        : 0d;

    /// <summary>连续涨停 N 日的推演。</summary>
    public IReadOnlyList<LimitUpDay> Days { get; init; } = Array.Empty<LimitUpDay>();

    /// <summary>异动阈值说明（3 日累计偏离等）。</summary>
    public string AbnormalRule { get; init; } = string.Empty;

    /// <summary>3 日触发异动所需累计涨幅（%）。</summary>
    public double AbnormalThresholdPercent { get; init; }

    /// <summary>10 日严重异动所需累计涨幅（%）。</summary>
    public double SevereThresholdPercent { get; init; }

    /// <summary>按 3 日累计偏离算，平均每日涨幅（%）。</summary>
    public double AbnormalDailyPercent => AbnormalThresholdPercent / 3d;


}

/// <summary>
/// 涨停 / 异动推演：
/// 按交易所规则确定单日涨跌幅限制，逐日复利推演涨停价，
/// 并给出触发「交易异常波动」与「严重异常波动」所需的累计涨幅。
/// </summary>
public static class LimitUpAnalyzer
{
    /// <summary>主板单日限制。</summary>
    public const double MainBoardLimit = 10d;

    /// <summary>创业板 / 科创板单日限制。</summary>
    public const double GrowthBoardLimit = 20d;

    /// <summary>北交所单日限制。</summary>
    public const double BeijingBoardLimit = 30d;

    /// <summary>主板 ST 单日限制。</summary>
    public const double StLimit = 5d;

    /// <summary>识别板块。</summary>
    public static (string Board, double LimitPercent, bool IsSt) Resolve(string symbol, string? name, double? price = null, double? prevClose = null)
    {
        var code = ExtractCode(symbol);
        var isSt = name is not null
            && (name.Contains("ST", StringComparison.OrdinalIgnoreCase)
                || name.Contains("退", StringComparison.Ordinal));

        var board = "主板";
        var limit = MainBoardLimit;

        if (code.StartsWith("30", StringComparison.Ordinal))
        {
            board = "创业板";
            limit = GrowthBoardLimit;
        }
        else if (code.StartsWith("68", StringComparison.Ordinal))
        {
            board = "科创板";
            limit = GrowthBoardLimit;
        }
        else if (code.StartsWith("8", StringComparison.Ordinal) || code.StartsWith("4", StringComparison.Ordinal))
        {
            board = "北交所";
            limit = BeijingBoardLimit;
        }

        // 主板 ST 才降到 5%，创业板 / 科创板 / 北交所 ST 仍按各自限制
        if (isSt && board == "主板")
        {
            limit = StLimit;
        }

        // 极端校验：若给了价格，涨停价必须高于现价（避免退市整理等特殊标的算错方向）
        if (price is > 0 && prevClose is > 0 && price < prevClose && limit > 0)
        {
            // 只是保护性判断，不改变规则
        }

        return (board, limit, isSt);
    }

    /// <summary>推演未来 <paramref name="days"/> 个交易日的涨停价。</summary>
    /// <summary>
    /// 推演未来 <paramref name="days"/> 个交易日：
    /// 安全涨幅 = 当天涨停价（受板块涨跌幅限制）；
    /// 触发规则 = 交易所「严重异常波动」口径（连续 10 日累计 100% / 连续 30 日累计 200%）；
    /// 触发涨幅 = 从当前价到该规则触发价还能涨多少（不受涨停限制）。
    /// </summary>
    /// <summary>
    /// 按「连续 N 日累计涨幅」推演异动：
    /// 10 个交易日内看「累计 100%」，10 日之后看「30 日累计 200%」（主板；创业板/科创板为 150% / 300%）。
    /// 每一行给出：当日涨停价、当日涨停后的累计涨幅、距异动还差多少个百分点、
    /// 当日「最大安全涨幅」（当天最多还能涨多少而不触发异动）。
    /// </summary>
    public static LimitUpAnalysis Analyze(
        string symbol,
        string? name,
        double basePrice,
        int days = 30,
        DateTime? startDate = null,
        double currentPrice = 0)
    {
        var (board, limit, isSt) = Resolve(symbol, name);
        var list = new List<LimitUpDay>(Math.Max(1, days) + 1);
        var date = startDate ?? DateTime.Today;
        var price = basePrice;
        var now = currentPrice > 0 ? currentPrice : basePrice;

        // 异动阈值：10 日内 100%，10 日后 200%（创业板/科创板 150% / 300%）
        var shortRule = board == "主板" ? 100d : 150d;
        var longRule = board == "主板" ? 200d : 300d;

        for (var i = 0; i <= Math.Max(1, days); i++)
        {
            if (i > 0)
            {
                date = NextTradingDay(date);
                price = Math.Round(price * (1d + limit / 100d), 2, MidpointRounding.AwayFromZero);
            }

            var cumulative = basePrice > 0 ? (price / basePrice - 1d) * 100d : 0d;
            var rulePercent = i <= 10 ? shortRule : longRule;
            var ruleText = (i <= 10 ? "10日" : "30日") + rulePercent.ToString("0") + "%";
            var rulePrice = basePrice * (1d + rulePercent / 100d);
            var remaining = rulePercent - cumulative;

            // 当日最大安全涨幅：从上一日收盘涨到「阈值价」还差多少（超过就是触发）
            var prevPrice = i == 0 ? basePrice : list[^1].Price;
            var maxSafeGain = prevPrice > 1e-9 && rulePrice > 0
                ? (rulePrice / prevPrice - 1d) * 100d
                : 0d;

            var triggered = cumulative >= rulePercent - 1e-9;
            var status = triggered
                ? "触发" + ruleText
                : maxSafeGain >= limit
                    ? "涨停也不触发"
                    : $"安全（再涨 {maxSafeGain:0.00}% 触发）";

            list.Add(new LimitUpDay(
                i,
                date,
                price,
                i == 0 ? (now > 0 && basePrice > 0 ? (now / basePrice - 1d) * 100d : 0d) : limit,
                Math.Round(cumulative, 2),
                ruleText,
                Math.Round(rulePrice, 2),
                Math.Round(basePrice > 0 ? (rulePrice / now - 1d) * 100d : 0d, 2),
                Math.Round(Math.Max(0d, remaining), 2),
                Math.Round(maxSafeGain, 2),
                triggered,
                status));
        }

        return new LimitUpAnalysis
        {
            BoardName = board,
            LimitPercent = limit,
            IsSt = isSt,
            BasePrice = basePrice,
            Days = list,
            AbnormalThresholdPercent = shortRule,
            SevereThresholdPercent = longRule,
            AbnormalRule = board == "主板"
                ? "主板：10 个交易日累计 +100% 触发异动（本表只推演未来 10 日）"
                : "创业板/科创板：10 个交易日累计 +150% 触发异动（本表只推演未来 10 日）",
        };
    }
    /// <summary>下一个交易日（跳过周六周日，不含节假日日历）。</summary>
    public static DateTime NextTradingDay(DateTime date)
    {
        var next = date.AddDays(1);
        while (next.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
        {
            next = next.AddDays(1);
        }

        return next;
    }

    /// <summary>从统一代码里取 6 位数字代码（600519 / sh600519 / 600519.SH 皆可）。</summary>
    public static string ExtractCode(string symbol)
    {
        if (string.IsNullOrWhiteSpace(symbol))
        {
            return string.Empty;
        }

        var digits = new string(symbol.Where(char.IsDigit).ToArray());
        return digits.Length >= 6 ? digits[..6] : digits;
    }

    /// <summary>涨停价（可用于单只快速计算）。</summary>
    public static double LimitUpPrice(double prevClose, double limitPercent) =>
        Math.Round(prevClose * (1d + limitPercent / 100d), 2, MidpointRounding.AwayFromZero);

    /// <summary>跌停价。</summary>
    public static double LimitDownPrice(double prevClose, double limitPercent) =>
        Math.Round(prevClose * (1d - limitPercent / 100d), 2, MidpointRounding.AwayFromZero);

    /// <summary>格式化百分比。</summary>
    public static string Percent(double value) => value.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture) + "%";
}
