// ********************************************
//  ClassName：       PortfolioPromptBuilder.cs
//  CreateTime：      2026-12-02  12:28
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-02  12:32
//  UpdateAuthor：    DeepSeek
//  ********************************************

using System.Globalization;
using System.Text;
using StockLab.Core.Models;
using StockLab.Core.Services;

namespace StockLab.Core.Services;

/// <summary>
/// 把当前持仓、均线与风险指标整理成一段给大模型看的说明，
/// 要求模型只基于这些数字判断，避免瞎编行情。
/// </summary>
public static class PortfolioPromptBuilder
{
    /// <summary>生成用户提示词。</summary>
    /// <param name="snapshot">持仓快照。</param>
    /// <param name="ma">每只标的的均线值：代码 → (周期, 值)。</param>
    /// <param name="risk">风险指标，可为空。</param>
    /// <param name="now">当前时间。</param>
    public static string Build(
        PortfolioSnapshot snapshot,
        IReadOnlyDictionary<string, IReadOnlyDictionary<int, double?>>? ma = null,
        RiskMetrics? risk = null,
        DateTime? now = null,
        string? extraInstruction = null,
        MarketOverview? overview = null,
        IReadOnlyDictionary<string, TurnoverInfo>? turnover = null)
    {
        var builder = new StringBuilder();
        var time = now ?? DateTime.Now;

        builder.AppendLine($"【时间】{time:yyyy-MM-dd HH:mm}（{(Models.TradingSession.IsTradingTime(time) ? "交易时段" : "非交易时段")}）");
        builder.AppendLine($"【口径】价格按“{(snapshot.Holdings.Any(h => h.IsLive) ? "实时价" : "最新收盘价")}”，成本与数量由用户手工录入");
        builder.AppendLine();

        builder.AppendLine("【持仓明细】");
        builder.AppendLine("代码 | 名称 | 成本 | 数量 | 现价 | 市值 | 盈亏 | 盈亏率 | 日涨幅 | 偏离率(MA) | 信号 | 均线");
        foreach (var holding in snapshot.Holdings)
        {
            var maText = "-";
            if (ma is not null && ma.TryGetValue(holding.Symbol, out var map) && map.Count > 0)
            {
                maText = string.Join(" ", map
                    .Where(p => p.Value.HasValue)
                    .OrderBy(p => p.Key)
                    .Select(p => $"MA{p.Key}={(p.Value!.Value).ToString("0.00", CultureInfo.InvariantCulture)}"));
            }

            builder.AppendLine(string.Join(" | ",
                holding.ShortCode,
                holding.Name,
                holding.Cost.ToString("0.000", CultureInfo.InvariantCulture),
                holding.Shares.ToString("0", CultureInfo.InvariantCulture),
                holding.HasError ? "取数失败" : holding.Price.ToString("0.000", CultureInfo.InvariantCulture),
                holding.HasError ? "-" : holding.MarketValue.ToString("0", CultureInfo.InvariantCulture),
                holding.HasError ? "-" : holding.Profit.ToString("+0;-0;0", CultureInfo.InvariantCulture),
                holding.HasError ? "-" : (holding.ProfitRate * 100).ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture) + "%",
                holding.HasError ? "-" : (holding.DayChange * 100).ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture) + "%",
                holding.HasError ? "-" : (holding.Deviation * 100).ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture) + "%",
                holding.HasError ? "-" : holding.Signal,
                maText));
        }

        builder.AppendLine();
        var totals = snapshot.Totals;
        builder.AppendLine("【账户汇总】");
        builder.AppendLine($"总市值 {totals.MarketValue:0} 元，总成本 {totals.CostValue:0} 元，总盈亏 {totals.Profit:+0;-0;0} 元（{totals.ProfitRate * 100:0.00}%），"
            + $"今日 {totals.DayProfit:+0;-0;0} 元（{totals.DayChangeRate * 100:0.00}%），本月至今 {totals.MonthProfit:+0;-0;0} 元（{totals.MonthChangeRate * 100:0.00}%），"
            + $"上涨 {totals.UpCount} 只 / 下跌 {totals.DownCount} 只，行情日 {totals.AsOf:yyyy-MM-dd}");

        if (risk is not null)
        {
            builder.AppendLine();
            builder.AppendLine("【组合风险（近 250 交易日、按当前份额折算）】");
            builder.AppendLine($"区间收益 {risk.PeriodReturn * 100:0.00}%，年化 {risk.AnnualReturn * 100:0.00}%，"
                + $"年化波动 {risk.AnnualVolatility * 100:0.00}%，最大回撤 {risk.MaxDrawdown * 100:0.00}%，"
                + $"夏普 {risk.Sharpe:0.00}，Beta {risk.Beta:0.00}，相关性 {risk.Correlation:0.00}");
        }

        builder.AppendLine();
        builder.AppendLine("【请你输出】");
        builder.AppendLine("1. 结构判断：当前持仓的集中度、盈亏结构与均线位置（谁强谁弱，是否偏离过大）；");
        builder.AppendLine("2. 风险提示：最多 3 条，指出最需要关注的点（回撤、单一标的权重、偏离率触及阈值等）；");
        builder.AppendLine("3. 观察与操作建议：针对每只标的给出“继续持有 / 减仓观察 / 分批止盈止损”的倾向与触发条件（用上面的均线与偏离率阈值说话）；");
        if (!string.IsNullOrWhiteSpace(extraInstruction))
        {
            builder.AppendLine();
            builder.AppendLine("【本次任务的额外要求】");
            builder.AppendLine(extraInstruction.Trim());
        }

        // —— 量化视角：大盘 / 量能 / 题材 / 换手，缺数据就跳过 ——
        if (overview is not null && overview.Indices.Count > 0)
        {
            builder.AppendLine();
            builder.AppendLine("【大盘环境】");
            foreach (var index in overview.Indices)
            {
                builder.AppendLine($"- {index.Name} {index.Price:0.00}（{index.ChangePercent:+0.00;-0.00;0.00}%），成交额 {(index.Amount / 1e8):0}亿");
            }

            if (overview.TotalAmount > 0)
            {
                builder.AppendLine($"- 两市成交额合计 {(overview.TotalAmount / 1e8):0}亿");
            }
        }

        if (overview is not null && overview.TopSectors.Count > 0)
        {
            builder.AppendLine();
            builder.AppendLine("【题材 / 板块】");
            builder.AppendLine($"- 上涨板块 {overview.SectorUp} 个、下跌 {overview.SectorDown} 个");
            builder.AppendLine("- 领涨：" + string.Join("、", overview.TopSectors.Take(6).Select(s => $"{s.Name} {s.ChangeText}")));
            if (overview.LimitUp > 0)
            {
                builder.AppendLine($"- 涨停 {overview.LimitUp} 家（最高 {overview.MaxBoards} 连板），炸板 {overview.LimitFailed} 家");
            }
        }

        if (turnover is { Count: > 0 } && snapshot.Holdings.Count > 0)
        {
            builder.AppendLine();
            builder.AppendLine("【换手 / 量比】");
            foreach (var holding in snapshot.Holdings.Where(h => !h.HasError))
            {
                if (turnover.TryGetValue(holding.Symbol, out var info))
                {
                    builder.AppendLine($"- {holding.Name} 换手 {info.TurnoverRate:0.00}%，量比 {info.VolumeRatio:0.00}");
                }
            }
        }
        builder.AppendLine("4. 一句话总结。");
        builder.AppendLine("要求：必须引用上面给出的具体数字（指数涨跌与成交额、板块强弱、涨停家数、每只标的的换手率与量比、MA 与偏离率），不要写空泛结论；没给到的数据就说没有，不要编造；结尾注明\u201C不构成投资建议\u201D。");

        return builder.ToString();
    }
}
