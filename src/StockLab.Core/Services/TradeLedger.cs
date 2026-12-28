// ********************************************
//  ClassName：       TradeLedger.cs
//  CreateTime：      2026-12-04  16:24
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-04  16:26
//  UpdateAuthor：    DeepSeek
//  ********************************************

using StockLab.Core.Models;

namespace StockLab.Core.Services;

/// <summary>
/// 成交账本：按「移动加权平均成本法」结算持仓、成本与已实现盈亏（A 股券商通用口径）。
///
/// 规则：
/// - 买入：持股增加，成本 =（原成本 × 原股数 + 成交价 × 本次股数 + 手续费）÷ 新股数
/// - 卖出：已实现盈亏 +=（成交价 − 成本）× 卖出股数 − 手续费；持股减少，成本价不变
/// - 卖出超过持股时，超出部分不计盈亏（防止脏数据把成本算成负数）
/// </summary>
public static class TradeLedger
{
    /// <summary>按成交时间结算全部记录。</summary>
    public static TradeLedgerSummary Settle(IEnumerable<TradeEntry> entries)
    {
        var ordered = entries
            .Where(e => e.Shares > 0 && e.Price > 0)
            .OrderBy(e => e.Date)
            .ThenBy(e => e.Id, StringComparer.Ordinal)
            .ToList();

        var positions = new Dictionary<string, TradePosition>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in ordered)
        {
            if (string.IsNullOrWhiteSpace(entry.Symbol))
            {
                continue;
            }

            if (!positions.TryGetValue(entry.Symbol, out var position))
            {
                position = new TradePosition { Symbol = entry.Symbol, Name = entry.Name };
                positions[entry.Symbol] = position;
            }

            if (string.IsNullOrWhiteSpace(position.Name) && !string.IsNullOrWhiteSpace(entry.Name))
            {
                position.Name = entry.Name;
            }

            position.Count++;
            position.Fee += entry.Fee;

            if (entry.Side == TradeSide.Buy)
            {
                var newShares = position.Shares + entry.Shares;
                var costBase = position.Cost * position.Shares + entry.Amount + entry.Fee;
                position.Cost = newShares > 1e-9 ? costBase / newShares : 0d;
                position.Shares = newShares;
                position.BuyAmount += entry.Amount;
            }
            else
            {
                var sellShares = Math.Min(entry.Shares, position.Shares);
                position.RealizedProfit += (entry.Price - position.Cost) * sellShares - entry.Fee;
                position.Shares = Math.Max(0d, position.Shares - sellShares);
                position.SellAmount += entry.Amount;

                if (position.Shares < 1e-9)
                {
                    position.Shares = 0d;
                }
            }
        }

        var list = positions.Values
            .OrderBy(p => p.Symbol, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var sold = list.Where(p => p.SellAmount > 0).ToList();

        return new TradeLedgerSummary
        {
            Positions = list,
            RealizedProfit = list.Sum(p => p.RealizedProfit),
            Fee = list.Sum(p => p.Fee),
            Count = list.Sum(p => p.Count),
            WinRate = sold.Count == 0 ? 0d : (double)sold.Count(p => p.RealizedProfit > 0) / sold.Count,
        };
    }
}
