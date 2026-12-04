// ********************************************
//  ClassName：       SectorQuote.cs
//  CreateTime：      2026-12-02  15:00
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-02  15:02
//  UpdateAuthor：    DeepSeek
//  ********************************************

namespace StockLab.Core.Models;

/// <summary>板块行情（行业 / 概念）。</summary>
public sealed record SectorQuote(
    string Code,
    string Name,
    double ChangePercent,
    double Price,
    double ChangeAmount,
    double Amount = 0)
{
    /// <summary>是否上涨。</summary>
    public bool IsUp => ChangePercent >= 0;

    /// <summary>涨跌幅文本，带正负号。</summary>
    public string ChangeText => ChangePercent.ToString("+0.00;-0.00;0.00") + "%";
}
