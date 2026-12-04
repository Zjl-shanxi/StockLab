// ********************************************
//  ClassName：       AiTaskTemplate.cs
//  CreateTime：      2026-12-02  14:40
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-02  14:44
//  UpdateAuthor：    DeepSeek
//  ********************************************

namespace StockLab.Core.Models;

/// <summary>可一键执行的 AI 分析任务：不同任务给模型不同的“额外要求”。</summary>
public sealed record AiTaskTemplate(string Id, string Title, string Instruction, string Hint);

/// <summary>内置任务清单。</summary>
public static class AiTaskCatalog
{
    /// <summary>全部任务（第一个为默认）。</summary>
    public static readonly IReadOnlyList<AiTaskTemplate> All = new[]
    {
        new AiTaskTemplate(
            "review",
            "持仓体检",
            "重点评估集中度与风险敞口：单一标的权重是否过高、盈亏结构是否健康、哪些标的已偏离均线过远（用 MA20/MA60 与偏离率说明）。",
            "整体结构与风险"),
        new AiTaskTemplate(
            "plan",
            "交易计划",
            "给每只标的写出可执行的观察计划：触发买入/加仓的价格或偏离率区间、止盈止损位、以及“什么都不做”的条件。价格要结合现价与均线。",
            "每只标的的触发条件"),
        new AiTaskTemplate(
            "single",
            "单标的点评",
            "只点评持仓里权重最大的一只：它当前处于均线多头还是空头、偏离率处于什么分位、资金与消息面（若给了文章）是否配合、下一步怎么处理。",
            "聚焦第一重仓"),
        new AiTaskTemplate(
            "daily",
            "收盘复盘",
            "以复盘口吻写：今天账户发生了什么、哪些持仓拖累/贡献最大、明天的观察点与需要盯的数据（价格、均线、消息）。",
            "简洁复盘"),
        new AiTaskTemplate(
            "news",
            "消息面解读",
            "只解读用户勾选的文章：这些消息对相关标的是利好还是利空、影响的持续性、需要补充验证什么；没有勾选文章时直接说明“没有参考文章”。",
            "只谈消息"),
    };
}