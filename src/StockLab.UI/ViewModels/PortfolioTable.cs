// ********************************************
//  ClassName：       PortfolioTable.cs
//  CreateTime：      2026-11-30  22:02
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-01  14:32
//  UpdateAuthor：    DeepSeek
// ********************************************

using System.Collections.ObjectModel;
using StockLab.Core.Models;
using Avalonia.Media;
using StockLab.UI.Common;

namespace StockLab.UI.ViewModels;

/// <summary>持仓表的一列定义（表头 + 字段开关共用）。</summary>
public sealed class PortfolioColumn : ViewModelBase
{
    private bool _isVisible = true;

    public string Key { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    /// <summary>列宽（像素），表头与数据行共用保证对齐。</summary>
    public double Width { get; init; } = 80d;

    public TextAlignment Alignment { get; init; } = TextAlignment.Left;

    /// <summary>字段分组：基础 / 收益 / 周期 / 量能 / 偏离率 / 其他。</summary>
    public string Group { get; init; } = "基础";

    /// <summary>口径说明，表头悬浮提示用。</summary>
    public string Hint { get; init; } = string.Empty;

    public bool IsVisible
    {
        get => _isVisible;
        set => SetProperty(ref _isVisible, value);
    }
}

/// <summary>字段分组，用于「显示字段」区域按类展示。</summary>
public sealed class ColumnGroup
{
    public string Title { get; init; } = string.Empty;

    public IReadOnlyList<PortfolioColumn> Columns { get; init; } = Array.Empty<PortfolioColumn>();
}

/// <summary>
/// 持仓表中的一个单元格。可变更：盘中刷新时只改文本与颜色，不重建控件。
/// </summary>
public sealed class PortfolioCell : ViewModelBase
{
    private string _text = string.Empty;

    private IBrush _brush = Palette.Text;

    public double Width { get; init; } = 80d;

    public TextAlignment Alignment { get; init; } = TextAlignment.Left;

    public string Text
    {
        get => _text;
        set => SetProperty(ref _text, value);
    }

    public IBrush Brush
    {
        get => _brush;
        set => SetProperty(ref _brush, value);
    }
}

/// <summary>
/// 持仓表的一行（点击可载入编辑器，浮窗 / 吸顶快捷条也用同一份数据）。
/// 行对象会在多次刷新之间复用，只更新属性值，避免每秒重建控件造成卡顿。
/// </summary>
public sealed class HoldingRow : ViewModelBase
{
    /// <summary>昨收价（今日盈亏 = (现价-昨收) × 数量）。</summary>
    public double PrevClose { get; set; }

    private string _name = string.Empty;

    private string _priceText = string.Empty;

    private string _changeText = string.Empty;

    private IBrush _changeBrush = Palette.Secondary;

    private string _profitText = string.Empty;

    private IBrush _profitBrush = Palette.Secondary;

    private string _deviationText = string.Empty;

    private IBrush _deviationBrush = Palette.Secondary;

    private bool _isLive;

    private bool _isSelected;

    private IBrush _rowBrush = Brushes.Transparent;

    public string Symbol { get; init; } = string.Empty;

    public double Cost { get; set; }

    public double Shares { get; set; }

    public string Name
    {
        get => _name;
        set => SetProperty(ref _name, value);
    }

    /// <summary>现价文本（浮窗用）。</summary>
    public string PriceText
    {
        get => _priceText;
        set => SetProperty(ref _priceText, value);
    }

    /// <summary>涨跌幅文本（浮窗用）。</summary>
    public string ChangeText
    {
        get => _changeText;
        set => SetProperty(ref _changeText, value);
    }

    /// <summary>涨跌幅颜色（浮窗用）。</summary>
    public IBrush ChangeBrush
    {
        get => _changeBrush;
        set => SetProperty(ref _changeBrush, value);
    }

    /// <summary>盈亏文本（浮窗用）。</summary>
    public string ProfitText
    {
        get => _profitText;
        set => SetProperty(ref _profitText, value);
    }

    /// <summary>盈亏颜色（浮窗用）。</summary>
    public IBrush ProfitBrush
    {
        get => _profitBrush;
        set => SetProperty(ref _profitBrush, value);
    }

    /// <summary>偏离率文本（浮窗用）。</summary>
    public string DeviationText
    {
        get => _deviationText;
        set => SetProperty(ref _deviationText, value);
    }

    /// <summary>偏离率颜色（浮窗用）。</summary>
    public IBrush DeviationBrush
    {
        get => _deviationBrush;
        set => SetProperty(ref _deviationBrush, value);
    }

    /// <summary>是否使用盘中实时价。</summary>
    public bool IsLive
    {
        get => _isLive;
        set => SetProperty(ref _isLive, value);
    }

    public ObservableCollection<PortfolioCell> Cells { get; } = new();

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    /// <summary>行背景：选中时为浅色高亮。</summary>
    public IBrush RowBrush
    {
        get => _rowBrush;
        set => SetProperty(ref _rowBrush, value);
    }
}

/// <summary>详情图上的均线开关（可同时勾选多条，5 / 10 / 20 / 60 …）。</summary>
public sealed class MaOption : ViewModelBase
{
    private bool _isOn;

    public int Period { get; init; }

    public string Label => $"MA{Period}";

    public bool IsOn
    {
        get => _isOn;
        set => SetProperty(ref _isOn, value);
    }
}

/// <summary>详情图的区间选择（近 1 月 / 3 月 / 6 月 / 1 年 / 全部）。</summary>
public sealed class RangeOption : ViewModelBase
{
    private bool _isActive;

    public string Label { get; init; } = string.Empty;

    /// <summary>交易日数量；0 表示全部。</summary>
    public int Days { get; init; }

    public bool IsActive
    {
        get => _isActive;
        set => SetProperty(ref _isActive, value);
    }
}
/// <summary>盘口一行（卖五→买五）。</summary>
public sealed class BookRow : ViewModelBase
{
    public string Label { get; init; } = string.Empty;

    public double Price { get; init; }

    public string PriceText => Price.ToString("0.00");

    public double Volume { get; init; }

    /// <summary>手数按量级显示（万 / 亿）。</summary>
    public string VolumeText => Common.Format.AmountShort(Volume) + "手";

    /// <summary>相对本侧最大挂单的比例，用于画背景条。</summary>
    public double Ratio { get; init; }

    /// <summary>背景条宽度（像素），按比例换算。</summary>
    public double BarWidth => Math.Max(3d, Math.Round(112d * Ratio));

    public bool IsAsk { get; init; }

    public Avalonia.Media.IBrush Tone => IsAsk ? Common.Palette.Down : Common.Palette.Up;

    public static BookRow From(BookLevel level, string label, bool isAsk, double maxVolume) => new()
    {
        Label = label,
        Price = level.Price,
        Volume = level.Volume,
        Ratio = maxVolume > 1e-9 ? Math.Clamp(level.Volume / maxVolume, 0.02, 1) : 0.02,
        IsAsk = isAsk,
    };
}

/// <summary>资讯列表里的一行。</summary>
public sealed class NewsRow : ViewModelBase
{
    public NewsItem Item { get; init; } = new();

    public string Title => Item.Title;

    public string TimeText => Item.Time == DateTime.MinValue ? string.Empty : Item.Time.ToString("MM-dd HH:mm");

    public string Media => Item.Media;

    public string Summary => Item.Summary;

}
/// <summary>板块行情一行（供条形图展示）。</summary>
public sealed class SectorRow : ViewModelBase
{
    public string Name { get; init; } = string.Empty;

    public double ChangePercent { get; init; }

    public string ChangeText => ChangePercent.ToString("+0.00;-0.00;0.00") + "%";

    public bool IsUp => ChangePercent >= 0;

    public Avalonia.Media.IBrush Tone => IsUp ? Common.Palette.Up : Common.Palette.Down;

    /// <summary>磁贴底色（按涨跌幅透明度变化，越强越显眼）。</summary>
    public Avalonia.Media.IBrush Tile => new Avalonia.Media.SolidColorBrush(
        Avalonia.Media.Color.FromArgb(
            (byte)Math.Clamp(28 + Math.Abs(ChangePercent) * 14, 28, 130),
            IsUp ? (byte)0xFF : (byte)0x2B,
            IsUp ? (byte)0x5C : (byte)0xD9,
            IsUp ? (byte)0x6C : (byte)0xA0));

    /// <summary>条宽（像素），按 |涨跌幅| 相对最大值换算。</summary>
    public double BarWidth { get; init; }

    public static SectorRow From(SectorQuote quote, double maxAbs) => new()
    {
        Name = quote.Name,
        ChangePercent = quote.ChangePercent,
        BarWidth = Math.Max(4d, Math.Round(120d * (maxAbs > 1e-9 ? Math.Abs(quote.ChangePercent) / maxAbs : 0d))),
    };
}
/// <summary>涨停梯队一层（6连板 / 3连板 / 首板…）。</summary>
public sealed class LadderRow : ViewModelBase
{
    public string Title { get; init; } = string.Empty;

    /// <summary>层标签：最高标 / 低位标 / 首晋板。</summary>
    public string LayerTag { get; init; } = string.Empty;

    public IReadOnlyList<LadderStockRow> Stocks { get; init; } = Array.Empty<LadderStockRow>();

    public string CountText => Stocks.Count + " 只";

    public Avalonia.Media.IBrush AccentTone => LayerTag switch
    {
        "最高标" => Common.Palette.Up,
        "低位标" => Common.Palette.Warn,
        _ => Common.Palette.Accent,
    };
}

/// <summary>梯队里的一只票（N天M板 按连板强度配色，板型单独标）。</summary>
public sealed class LadderStockRow : ViewModelBase
{
    public string Name { get; init; } = string.Empty;

    public string Code { get; init; } = string.Empty;

    public string SealTime { get; init; } = string.Empty;

    /// <summary>当前连板数。</summary>
    public int Boards { get; init; }

    /// <summary>区间内涨停次数（N天M板 的 M）。</summary>
    public int StatCount { get; init; }

    /// <summary>N天M板。</summary>
    public string BoardsText { get; init; } = string.Empty;

    /// <summary>板型：一字板 / T字板 / 换手板 / 断板。</summary>
    public string PatternText { get; init; } = string.Empty;

    public string FundText { get; init; } = string.Empty;

    /// <summary>跨日状态：晋级 / 炸板 / 断板（仅昨日梯队填）。</summary>
    public string StatusText { get; init; } = string.Empty;

    /// <summary>是否带跨日状态标签。</summary>
    public bool HasStatus => StatusText.Length > 0;

    /// <summary>跨日状态配色：晋级红（涨）、断板绿（跌）、炸板黄。</summary>
    public Avalonia.Media.IBrush StatusTone => StatusText switch
    {
        "晋级" => Common.Palette.Up,
        "炸板" => Common.Palette.Warn,
        "断板" => Common.Palette.Down,
        _ => Common.Palette.Secondary,
    };

    public string PriceText { get; init; } = string.Empty;

    public bool HasFund => FundText.Length > 0;

    /// <summary>多日多板（区间涨停 ≥3 次或连板 ≥4）→ 用金色高亮。</summary>
    public bool IsHot => StatCount >= 3 || Boards >= 4;

    /// <summary>N天M板 标签底色：按连板强度分级，避免淡蓝看不清。</summary>
    public Avalonia.Media.IBrush BoardsTone
    {
        get
        {
            if (Boards >= 5 || StatCount >= 6)
            {
                return new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#FFB300")); // 金
            }

            if (Boards >= 4 || StatCount >= 4)
            {
                return new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#FF5C6C")); // 红
            }

            if (Boards >= 2)
            {
                return new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#FF8A3D")); // 橙
            }

            return new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#4C8DFF"));     // 蓝（首板）
        }
    }

    /// <summary>标签文字颜色：金色底用深色字，其余白字。</summary>
    public Avalonia.Media.IBrush BoardsForeground => Boards >= 5 || StatCount >= 6
        ? new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#3A2A00"))
        : Avalonia.Media.Brushes.White;

    /// <summary>板型标签底色（中性，不与板数抢色）。</summary>
    public Avalonia.Media.IBrush PatternTone => PatternText switch
    {
        "一字板" => new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#3A1F26")),
        "T字板" => new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#3A2F1A")),
        "断板" => new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#1F3A31")),
        _ => new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#232A38")),
    };

    /// <summary>板型标签文字颜色。</summary>
    public Avalonia.Media.IBrush PatternForeground => PatternText switch
    {
        "一字板" => new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#FF8F9B")),
        "T字板" => new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#FFC46B")),
        "断板" => new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#5FE3B8")),
        _ => new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.Parse("#9FB0CB")),
    };

    public string Tip => $"{Name} {Code} · {BoardsText} · 首封 {SealTime} · {PatternText}" + (HasFund ? $" · 封单 {FundText}" : string.Empty);
}
/// <summary>盘口明细一项（标签 + 数值 + 红绿倾向）。</summary>
public sealed record BookStat(string Label, string Value, bool Positive)
{
    public Avalonia.Media.IBrush Tone => Positive ? Common.Palette.Up : Common.Palette.Down;
}

/// <summary>涨停推演的一行（日期 / 涨停价 / 涨幅 / 累计）。</summary>
public sealed record LimitUpRow(
    int Day,
    string DateText,
    string PriceText,
    string CumulativeText,
    string RemainingText,
    string MaxSafeGainText,
    string StatusText,
    bool IsTrigger)
{
    /// <summary>触发日整行底色（浅红），便于一眼定位。</summary>
    public Avalonia.Media.IBrush RowBackground => IsTrigger
        ? new Avalonia.Media.SolidColorBrush(Avalonia.Media.Color.FromArgb(38, 255, 92, 108))
        : Avalonia.Media.Brushes.Transparent;

    /// <summary>「距异动」颜色：剩余越少越红。</summary>
    public Avalonia.Media.IBrush RemainingTone
    {
        get
        {
            if (RemainingText is "—" or "")
            {
                return Common.Palette.Muted;
            }

            var value = double.TryParse(RemainingText.TrimEnd('%'), out var v) ? v : 99d;
            return value <= 10 ? Common.Palette.Up : Common.Palette.Secondary;
        }
    }

    /// <summary>安全涨幅颜色：小于涨停幅度说明当天会被异动 → 红。</summary>
    public Avalonia.Media.IBrush SafeTone => IsTrigger
        ? Common.Palette.Up
        : MaxSafeGainText is "—" ? Common.Palette.Muted : Common.Palette.Text;

    /// <summary>状态文字颜色。</summary>
    public Avalonia.Media.IBrush StatusTone => IsTrigger
        ? Common.Palette.Up
        : StatusText.Contains("不触发", StringComparison.Ordinal) ? Common.Palette.Muted : Common.Palette.Secondary;
}
/// <summary>自选股一行：只跟价格，不计成本。</summary>
public sealed class WatchRow : ViewModelBase
{
    public string Symbol { get; init; } = string.Empty;

    public string Code => Symbol.Length > 2 ? Symbol[2..] : Symbol;

    public string Name { get; set; } = string.Empty;

    public double AddedPrice { get; init; }

    public DateTime AddedAt { get; init; }

    public string AddedAtText => AddedAt.ToString("MM-dd HH:mm");

    private double _price;

    public double Price
    {
        get => _price;
        set
        {
            if (SetProperty(ref _price, value))
            {
                OnPropertyChanged(nameof(PriceText));
                OnPropertyChanged(nameof(ChangeSinceAdd));
                OnPropertyChanged(nameof(ChangeSinceAddText));
                OnPropertyChanged(nameof(Tone));
            }
        }
    }

    public string PriceText => Price > 0 ? Price.ToString("0.00") : "--";

    /// <summary>加入自选以来的涨跌幅（%）。</summary>
    public double ChangeSinceAdd => AddedPrice > 1e-9 && Price > 0 ? (Price - AddedPrice) / AddedPrice * 100d : 0d;

    public string ChangeSinceAddText => AddedPrice > 1e-9 && Price > 0
        ? ChangeSinceAdd.ToString("+0.00;-0.00;0.00") + "%"
        : "--";

    public Avalonia.Media.IBrush Tone => ChangeSinceAdd >= 0 ? Common.Palette.Up : Common.Palette.Down;
}
/// <summary>
/// 未来某个 T+ 交易日的异动空间：异动价、可涨点数、可涨百分比与约束规则。
/// </summary>
public sealed record AbnormalRowVm(
    string DayText,
    string RulePriceText,
    string SpacePointsText,
    string SpacePercentText,
    string RuleText,
    bool IsHit,
    bool IsMax)
{
    /// <summary>最大绕异动点数所在行用强调底色。</summary>
    public Avalonia.Media.IBrush RowBackground => IsMax
        ? Common.Palette.AccentSoft
        : Avalonia.Media.Brushes.Transparent;

    public Avalonia.Media.IBrush Tone => IsHit
        ? Common.Palette.Up
        : IsMax ? Common.Palette.Accent : Common.Palette.Text;
}
/// <summary>成交记录表格里的一行。</summary>
public sealed class DealRow : ViewModelBase
{
    public string Id { get; init; } = string.Empty;

    public string Symbol { get; init; } = string.Empty;

    public string DateText { get; init; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public bool IsBuy { get; init; }

    public string SideText => IsBuy ? "买入" : "卖出";

    public Avalonia.Media.IBrush SideTone => IsBuy ? Common.Palette.Up : Common.Palette.Down;

    public string PriceText { get; init; } = string.Empty;

    public string SharesText { get; init; } = string.Empty;

    public string AmountText { get; init; } = string.Empty;

    public string FeeText { get; init; } = string.Empty;

	public string Note { get; init; } = string.Empty;
}

/// <summary>成交汇总里的一行（按标的）。</summary>
public sealed record DealStatRow(
    string Name,
    string Symbol,
    string SharesText,
    string CostText,
    string RealizedText,
    Avalonia.Media.IBrush RealizedTone);
/// <summary>提醒规则表格里的一行。</summary>
	public sealed class AlertRow : ViewModelBase
{
    public string Id { get; init; } = string.Empty;

    public string Symbol { get; init; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public string KindText { get; init; } = string.Empty;

    public string ConditionText { get; init; } = string.Empty;

    public string LastText { get; init; } = "未触发";

    public string Note { get; init; } = string.Empty;

	/// <summary>是否有备注（空备注时隐藏第三行，避免留白）。</summary>
	public bool HasNote => !string.IsNullOrWhiteSpace(Note);

    private bool _enabled;

    public bool Enabled
    {
        get => _enabled;
        set
        {
            if (SetProperty(ref _enabled, value))
            {
                OnPropertyChanged(nameof(Tone));
            }
        }
    }

	public Avalonia.Media.IBrush Tone => Enabled ? Common.Palette.Accent : Common.Palette.Muted;

	/// <summary>启用 / 停用按钮文案。</summary>
	public string ToggleText => Enabled ? "停用" : "启用";
}

/// <summary>提醒策略编辑器的标的下拉项。</summary>
public sealed record AlertSymbolOption(string Symbol, string Display);

/// <summary>提醒策略编辑器的条件下拉项。</summary>
public sealed record AlertKindOption(AlertKind Kind, string Label);
/// <summary>浮窗底部的大盘指数一行。</summary>
public sealed record IndexRow(string Name, string PriceText, string ChangeText, Avalonia.Media.IBrush Tone)
{
    /// <summary>涨跌方向的前缀（▲/▼），让方向一眼可辨。</summary>
    public string Arrow => ChangeText.StartsWith("-", StringComparison.Ordinal) ? "▼" : "▲";
}
