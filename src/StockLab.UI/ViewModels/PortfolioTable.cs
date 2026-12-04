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

/// <summary>资讯列表里的一行（可勾选，勾选后参与 AI 分析）。</summary>
public sealed class NewsRow : ViewModelBase
{
    private bool _isSelected;

    public NewsItem Item { get; init; } = new();

    public string Title => Item.Title;

    public string TimeText => Item.Time == DateTime.MinValue ? string.Empty : Item.Time.ToString("MM-dd HH:mm");

    public string Media => Item.Media;

    public string Summary => Item.Summary;

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}
/// <summary>聊天里的一条气泡（用户 / 助手），支持流式追加。</summary>
public sealed class ChatBubble : ViewModelBase
{
    private string _text;

    public ChatBubble(bool isUser, string text, DateTime at)
    {
        IsUser = isUser;
        _text = text;
        At = at;
    }

    public bool IsUser { get; }

    public DateTime At { get; }

    public string TimeText => At.ToString("HH:mm:ss");

    public string Text
    {
        get => _text;
        private set => SetProperty(ref _text, value);
    }

    /// <summary>是否助手（决定左右对齐与配色）。</summary>
    public bool IsAssistant => !IsUser;

    public Avalonia.Media.IBrush Tone => IsUser ? Common.Palette.Accent : Common.Palette.Text;

    /// <summary>流式追加一段文本。</summary>
    public void Append(string delta) => Text = _text + delta;
}

/// <summary>历史会话列表项。</summary>
public sealed class ChatSessionItem : ViewModelBase
{
    public ChatSessionItem(AiChatSession session) => Session = session;

    public AiChatSession Session { get; }

    public string Title => Session.Title;

    public string Hint => Session.UpdatedAt.ToString("MM-dd HH:mm") + " · " + Session.Messages.Count + " 条";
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
/// <summary>涨停梯队一层（5连板 / 首板…）。</summary>
public sealed class LadderRow : ViewModelBase
{
    public string Title { get; init; } = string.Empty;

    public IReadOnlyList<LadderStockRow> Stocks { get; init; } = Array.Empty<LadderStockRow>();

    public string CountText => Stocks.Count + " 家";
}

/// <summary>梯队里的一只票（带一字 / 断板 / 回封角标）。</summary>
public sealed class LadderStockRow : ViewModelBase
{
    public string Name { get; init; } = string.Empty;

    public string Code { get; init; } = string.Empty;

    public string SealTime { get; init; } = string.Empty;

    public string Badge { get; init; } = string.Empty;

    public bool HasBadge => Badge.Length > 0;

    public Avalonia.Media.IBrush BadgeTone => Badge switch
    {
        "一字" => Common.Palette.Up,
        "断板" => Common.Palette.Down,
        _ => Common.Palette.Muted,
    };

    public string Tip => $"{Name} {Code} 首封 {SealTime}" + (HasBadge ? $" · {Badge}" : string.Empty);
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
/// <summary>盘口明细一项（标签 + 数值 + 红绿倾向）。</summary>
public sealed record BookStat(string Label, string Value, bool Positive)
{
    public Avalonia.Media.IBrush Tone => Positive ? Common.Palette.Up : Common.Palette.Down;
}
/// <summary>截图识别出的一条待确认持仓。</summary>
public sealed class ImportRow : ViewModelBase
{
    private bool _isSelected = true;

    private double _cost;

    private double _shares;

    public string Symbol { get; init; } = string.Empty;

    public string Code { get; init; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public double Cost
    {
        get => _cost;
        set => SetProperty(ref _cost, value);
    }

    public double Shares
    {
        get => _shares;
        set => SetProperty(ref _shares, value);
    }

    /// <summary>按成本与数量算出的市值，便于用户核对。</summary>
    public string AmountText => (Cost * Shares).ToString("N2");
}

/// <summary>涨停推演的一行（日期 / 涨停价 / 涨幅 / 累计）。</summary>
public sealed record LimitUpRow(int Day, string DateText, string PriceText, string DayText, string TotalText);