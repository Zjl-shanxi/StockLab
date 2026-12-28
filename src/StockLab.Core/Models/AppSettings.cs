// ********************************************
//  ClassName：       AppSettings.cs
//  CreateTime：      2026-11-30  20:48
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  20:52
//  UpdateAuthor：    DeepSeek
// ********************************************

using System.Text.Json.Serialization;

namespace StockLab.Core.Models;

/// <summary>一只自选标的。</summary>
public class WatchlistEntry
{
    /// <summary>标的代码，统一存成 sh600519 / sz000001 形式。</summary>
    public string Symbol { get; set; } = string.Empty;

    /// <summary>标的名称，首次成功取数后回填。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>是否参与「多标的对比」。</summary>
    public bool Selected { get; set; } = true;

    /// <summary>是否由持仓派生（持仓与自选股共用同一份配置）。</summary>
    public bool IsHolding { get; set; }
}

/// <summary>
/// 需要跨会话保存的配置：自选股清单、上次使用的回测参数、上次选择的数据平台。
/// </summary>
public class AppSettings
{
    /// <summary>配置版本，便于以后做迁移。</summary>
    public int Version { get; set; } = 1;

    /// <summary>自选股列表（保持用户添加顺序）。</summary>
    public List<WatchlistEntry> Watchlist { get; set; } = new();

    /// <summary>自选股（只跟踪价格，不计入成本与盈亏）。</summary>
    public List<WatchItem> WatchItems { get; set; } = new();

    /// <summary>成交记录（用于持仓成本与已实现盈亏）。</summary>
    public List<TradeEntry> Trades { get; set; } = new();

    /// <summary>提醒规则（价格 / 偏离率 / 异动线）。</summary>
    public List<AlertRule> Alerts { get; set; } = new();

    /// <summary>上次使用的回测参数，启动时回填。</summary>
    public BacktestRequest? Parameters { get; set; }

    /// <summary>上次选择的数据平台标识；空字符串表示「自动」。</summary>
    public string ProviderId { get; set; } = string.Empty;

    /// <summary>浮窗显示 / 隐藏的全局热键（空 = 不注册），如 Ctrl+Alt+F。</summary>
    public string HotkeyToggleFloat { get; set; } = "Ctrl+Alt+F";

    /// <summary>实时行情源优先级（id 列表，靠前的先用）。</summary>
    public List<string> RealtimePriority { get; set; } = new();

    /// <summary>日线数据源优先级（id 列表，靠前的先用）。</summary>
    public List<string> DailyPriority { get; set; } = new();

    /// <summary>页面卡片布局（排序 / 显隐）。</summary>
    public List<LayoutWidgetSetting> Layout { get; set; } = new();

    /// <summary>界面主题：dark / light。</summary>
    public string Theme { get; set; } = "system";

    /// <summary>是否在因子、均线、偏离率等参数旁显示新手说明（默认打开）。</summary>
    public bool ShowHelpHints { get; set; } = true;

    /// <summary>持仓看板：持仓清单、字段显示偏好、偏离率参数。</summary>
    public PortfolioSettings Portfolio { get; set; } = PortfolioSettings.CreateDefault();

    /// <summary>空配置：不预置任何示例持仓，避免把示例数据当成自己的持仓。</summary>
    public static AppSettings CreateDefault() => new();
}

/// <summary>一条持仓记录。</summary>
public class HoldingEntry
{
    public string Symbol { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>每股成本价。</summary>
    public double Cost { get; set; }

    /// <summary>持有数量。</summary>
    public double Shares { get; set; }

    /// <summary>今日买入的股数（这部分只按买入价算今日盈亏）。</summary>
    public double TodayBuyShares { get; set; }

    /// <summary>今日买入的成交均价。</summary>
    public double TodayBuyPrice { get; set; }
}

/// <summary>持仓看板的持久化配置。</summary>
public class PortfolioSettings
{
    public int MaPeriod { get; set; } = 20;

    public double BuyDeviation { get; set; } = -5d;

    public double SellDeviation { get; set; } = 5d;

    /// <summary>当前显示的字段（列）键。</summary>
    public List<string> VisibleColumns { get; set; } = new();

    /// <summary>上次退出时是否在日间监测（下次启动自动恢复）。</summary>
    public bool RealtimeEnabled { get; set; }

    /// <summary>监测刷新间隔（秒）。</summary>
    public int RealtimeIntervalSeconds { get; set; } = 1;

    public List<HoldingEntry> Holdings { get; set; } = new();

    /// <summary>默认字段与偏离率参数（不含示例持仓）。</summary>
    public static PortfolioSettings CreateDefault()
    {
        return new PortfolioSettings
        {
            VisibleColumns = new List<string>
            {
                "code", "name", "shares", "cost", "price", "value",
                "profit", "profitRate", "profitBeforeMonth", "monthProfit", "deviation", "signal",
            },
        };
    }
}

/// <summary>配置文件的 System.Text.Json 源生成上下文，保证 WASM/AOT 裁剪后仍可序列化。</summary>
[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(WatchlistEntry))]
[JsonSerializable(typeof(HoldingEntry))]
[JsonSerializable(typeof(PortfolioSettings))]
[JsonSerializable(typeof(BacktestRequest))]
public partial class AppSettingsJsonContext : JsonSerializerContext
{
}
