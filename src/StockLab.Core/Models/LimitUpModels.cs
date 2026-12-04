// ********************************************
//  ClassName：       LimitUpModels.cs
//  CreateTime：      2026-12-02  15:30
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-02  15:34
//  UpdateAuthor：    DeepSeek
//  ********************************************

namespace StockLab.Core.Models;

/// <summary>涨停池里的一只票。</summary>
public sealed class LimitUpStock
{
    /// <summary>代码（6 位）。</summary>
    public string Code { get; init; } = string.Empty;

    /// <summary>名称。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>连板数（1 = 首板）。</summary>
    public int Boards { get; init; }

    /// <summary>所属板块。</summary>
    public string Sector { get; init; } = string.Empty;

    /// <summary>首次封板时间，形如 09:25:00。</summary>
    public string SealTime { get; init; } = string.Empty;

    /// <summary>炸板次数。</summary>
    public int OpenTimes { get; init; }

    /// <summary>一字板：开盘即封且没开过板。</summary>
    public bool IsOneLine { get; init; }

    /// <summary>断板：曾涨停但最终没封住（来自炸板池）。</summary>
    public bool IsFailed { get; init; }

    /// <summary>角标文本（一字 / 断板 / 回封）。</summary>
    public string Badge => IsFailed ? "断板" : IsOneLine ? "一字" : OpenTimes > 0 ? "回封" : string.Empty;

    /// <summary>是否有角标。</summary>
    public bool HasBadge => Badge.Length > 0;
}

/// <summary>按连板高度分组的一层梯队。</summary>
public sealed class LadderGroup
{
    /// <summary>标题：5连板 / 首板。</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>该层股票。</summary>
    public IReadOnlyList<LimitUpStock> Stocks { get; init; } = Array.Empty<LimitUpStock>();

    /// <summary>该层数量。</summary>
    public int Count => Stocks.Count;
}

/// <summary>当日涨停概览。</summary>
public sealed class LimitUpSnapshot
{
    /// <summary>涨停家数。</summary>
    public int Total { get; init; }

    /// <summary>炸板（断板）家数。</summary>
    public int FailedTotal { get; init; }

    /// <summary>梯队（高板在前）。</summary>
    public IReadOnlyList<LadderGroup> Ladders { get; init; } = Array.Empty<LadderGroup>();

    /// <summary>数据日期。</summary>
    public string Date { get; init; } = string.Empty;
}
