// ********************************************
//  ClassName：       AlertEvaluator.cs
//  CreateTime：      2026-12-04  16:44
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-04  16:46
//  UpdateAuthor：    DeepSeek
//  ********************************************

using StockLab.Core.Models;

namespace StockLab.Core.Services;

/// <summary>
/// 提醒求值：把规则与实时行情/均线/异动线比对，产出需要通知的条目。
///
/// 冷却策略：同一条规则默认 5 分钟内不重复提醒（避免盘中每秒刷新刷屏）。
/// </summary>
public static class AlertEvaluator
{
    /// <summary>默认冷却时间。</summary>
    public static readonly TimeSpan DefaultCooldown = TimeSpan.FromMinutes(5);

    /// <summary>求值一次。</summary>
    /// <param name="rules">规则集合。</param>
    /// <param name="quotes">代码 → 现价。</param>
    /// <param name="maValues">代码 → 均线值（可选）。</param>
    /// <param name="abnormalLines">代码 → 当日异动约束价（10 日 / 30 日规则中先触发者，可选）。</param>
    /// <param name="now">当前时间。</param>
    /// <param name="cooldown">冷却时长，默认 5 分钟。</param>
    public static IReadOnlyList<AlertHit> Evaluate(
        IEnumerable<AlertRule> rules,
        IReadOnlyDictionary<string, double> quotes,
        IReadOnlyDictionary<string, double>? maValues,
        IReadOnlyDictionary<string, double>? abnormalLines,
        DateTime now,
        TimeSpan? cooldown = null)
    {
        var hits = new List<AlertHit>();
        var gap = cooldown ?? DefaultCooldown;

        foreach (var rule in rules)
        {
            if (!rule.Enabled || string.IsNullOrWhiteSpace(rule.Symbol))
            {
                continue;
            }

            if (!quotes.TryGetValue(rule.Symbol, out var price) || price <= 0)
            {
                continue;
            }

            if (rule.LastTriggeredAt is { } last && now - last < gap)
            {
                continue;
            }

            var (hit, message) = rule.Kind switch
            {
                AlertKind.PriceAbove => (
                    price >= rule.Threshold && rule.Threshold > 0,
                    $"{Name(rule)} 现价 {price:0.00} ≥ 目标 {rule.Threshold:0.00}"),
                AlertKind.PriceBelow => (
                    price <= rule.Threshold && rule.Threshold > 0,
                    $"{Name(rule)} 现价 {price:0.00} ≤ 目标 {rule.Threshold:0.00}"),
                AlertKind.Deviation => EvaluateDeviation(rule, price, maValues),
                AlertKind.AbnormalLine => EvaluateAbnormal(rule, price, abnormalLines),
                _ => (false, string.Empty),
            };

            if (!hit)
            {
                continue;
            }

            rule.LastTriggeredAt = now;
            hits.Add(new AlertHit(rule, message, price, now));
        }

        return hits;
    }

    private static (bool Hit, string Message) EvaluateDeviation(
        AlertRule rule,
        double price,
        IReadOnlyDictionary<string, double>? maValues)
    {
        if (maValues is null || !maValues.TryGetValue(rule.Symbol, out var ma) || ma <= 1e-9)
        {
            return (false, string.Empty);
        }

        var deviation = (price - ma) / ma * 100d;
        var threshold = Math.Abs(rule.Threshold);
        var hit = Math.Abs(deviation) >= threshold;

        // 负偏离（跌到买点）与正偏离（涨到卖点）分别提示
        var side = deviation >= 0 ? "高于" : "低于";
        return (hit, $"{Name(rule)} 偏离率 {deviation:+0.00;-0.00}%（{side} MA{rule.MaPeriod} {ma:0.00}，阈值 ±{threshold:0.00}%）");
    }

    private static (bool Hit, string Message) EvaluateAbnormal(
        AlertRule rule,
        double price,
        IReadOnlyDictionary<string, double>? abnormalLines)
    {
        if (abnormalLines is null || !abnormalLines.TryGetValue(rule.Symbol, out var line) || line <= 1e-9)
        {
            return (false, string.Empty);
        }

        if (price < line)
        {
            return (false, string.Empty);
        }

        return (true, $"{Name(rule)} 现价 {price:0.00} 触及异动价 {line:0.00}（10 日 / 30 日规则先触发者）");
    }

    private static string Name(AlertRule rule) =>
        string.IsNullOrWhiteSpace(rule.Name) ? rule.Symbol : rule.Name;
}
