// ********************************************
//  ClassName：       AlertModels.cs
//  CreateTime：      2026-12-04  16:40
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-04  16:42
//  UpdateAuthor：    DeepSeek
//  ********************************************

namespace StockLab.Core.Models;

/// <summary>提醒类型。</summary>
public enum AlertKind
{
    /// <summary>价格高于阈值。</summary>
    PriceAbove = 0,

    /// <summary>价格低于阈值。</summary>
    PriceBelow = 1,

    /// <summary>偏离率（现价相对均线）超过阈值，正负都算。</summary>
    Deviation = 2,

    /// <summary>触及异动线（10 日累计 100% / 30 日累计 200%）。</summary>
    AbnormalLine = 3,
}

/// <summary>一条提醒规则。</summary>
public class AlertRule
{
    /// <summary>唯一标识。</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>标的代码（带市场前缀）。</summary>
    public string Symbol { get; set; } = string.Empty;

    /// <summary>名称。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>类型。</summary>
    public AlertKind Kind { get; set; } = AlertKind.PriceAbove;

    /// <summary>阈值：价格用元，偏离率用百分比，异动线忽略。</summary>
    public double Threshold { get; set; }

    /// <summary>均线周期（仅偏离率用）。</summary>
    public int MaPeriod { get; set; } = 20;

    /// <summary>是否启用。</summary>
    public bool Enabled { get; set; } = true;

    /// <summary>备注。</summary>
    public string Note { get; set; } = string.Empty;

    /// <summary>上次触发时间（用于冷却，避免每秒刷屏）。</summary>
    public DateTime? LastTriggeredAt { get; set; }
}

/// <summary>一次触发结果。</summary>
public sealed record AlertHit(
    AlertRule Rule,
    string Message,
    double Price,
    DateTime At);
