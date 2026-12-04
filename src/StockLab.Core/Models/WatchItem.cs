// ********************************************
//  ClassName：       WatchItem.cs
//  CreateTime：      2026-12-02  16:05
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-02  16:08
//  UpdateAuthor：    DeepSeek
//  ********************************************

namespace StockLab.Core.Models;

/// <summary>自选股：只跟踪，不计入持仓成本与盈亏。</summary>
public sealed class WatchItem
{
    /// <summary>统一代码，如 sh600519。</summary>
    public string Symbol { get; set; } = string.Empty;

    /// <summary>名称。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>加入自选的时间。</summary>
    public DateTime AddedAt { get; set; } = DateTime.Now;

    /// <summary>加入时的价格（用于计算「加入以来」涨跌）。</summary>
    public double AddedPrice { get; set; }
}
