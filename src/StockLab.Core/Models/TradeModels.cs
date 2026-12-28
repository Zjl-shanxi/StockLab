// ********************************************
//  ClassName：       TradeModels.cs
//  CreateTime：      2026-12-04  16:20
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-04  16:22
//  UpdateAuthor：    DeepSeek
//  ********************************************

namespace StockLab.Core.Models;

/// <summary>买卖方向。</summary>
public enum TradeSide
{
    /// <summary>买入。</summary>
    Buy = 0,

    /// <summary>卖出。</summary>
    Sell = 1,
}

/// <summary>一条成交记录。</summary>
public class TradeEntry
{
    /// <summary>唯一标识（用于增删改查与去重）。</summary>
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    /// <summary>成交日期。</summary>
    public DateTime Date { get; set; } = DateTime.Today;

    /// <summary>标的代码（带市场前缀，如 sh600519）。</summary>
    public string Symbol { get; set; } = string.Empty;

    /// <summary>名称（可空，展示用）。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>方向。</summary>
    public TradeSide Side { get; set; } = TradeSide.Buy;

    /// <summary>成交价。</summary>
    public double Price { get; set; }

    /// <summary>成交数量（股 / 份）。</summary>
    public double Shares { get; set; }

    /// <summary>手续费（含佣金、印花税、过户费）。</summary>
    public double Fee { get; set; }

    /// <summary>备注。</summary>
    public string Note { get; set; } = string.Empty;

    /// <summary>成交金额（不含费用）。</summary>
    public double Amount => Price * Shares;
}

/// <summary>按标的汇总的持仓与已实现盈亏（移动加权成本法）。</summary>
public sealed class TradePosition
{
    /// <summary>代码。</summary>
    public string Symbol { get; init; } = string.Empty;

    /// <summary>名称。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>当前持股数。</summary>
    public double Shares { get; set; }

    /// <summary>当前持仓成本价（含买入费用摊薄）。</summary>
    public double Cost { get; set; }

    /// <summary>已实现盈亏（已扣卖出费用）。</summary>
    public double RealizedProfit { get; set; }

    /// <summary>买入总额。</summary>
    public double BuyAmount { get; set; }

    /// <summary>卖出总额。</summary>
    public double SellAmount { get; set; }

    /// <summary>累计费用。</summary>
    public double Fee { get; set; }

    /// <summary>成交笔数。</summary>
    public int Count { get; set; }
}

/// <summary>整个账本的汇总。</summary>
public sealed class TradeLedgerSummary
{
    /// <summary>按标的汇总（按代码排序）。</summary>
    public IReadOnlyList<TradePosition> Positions { get; init; } = Array.Empty<TradePosition>();

    /// <summary>已实现盈亏合计。</summary>
    public double RealizedProfit { get; init; }

    /// <summary>累计费用合计。</summary>
    public double Fee { get; init; }

    /// <summary>成交笔数。</summary>
    public int Count { get; init; }

    /// <summary>胜率（已实现盈亏为正的标的占比，仅统计有卖出的标的）。</summary>
    public double WinRate { get; init; }
}
