// //*********************************************
// //                   _ooOoo_
// //                  o8888888o
// //                  88" . "88
// //                  (| -_ - |)
// //                  O =  / O
// //               ____ /`---'\____
// //              .'  \|     |//  `.
// //             /  \|||  :  |||//
// //            / _ ||||| -:- ||||| -
// //            |   | \  -  /// |   |
// //           | \_ | ''-- -/ '' |   |
// //             .-\__  `-`  ___ / -. /
// //         ___`. .'  /--.--  `. . __
// //      ."" '&lt;  `.___\_&lt;|>_/___.' > '"".
// //     | | :  `- \`.;` _ /`;.`/ - ` : | |
// //        `-.   \_ __ /__ _/   .-` /  /
// //======`-.____`-.___\_____/___.-`____.-'======
// //                   `=---='
// //^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^^
// //           佛祖保佑       永无BUG
// //*********************************************

using System.Collections.ObjectModel;
using System.Diagnostics;
using Avalonia.Media;
using Avalonia.Threading;
using StockLab.Core.Data;
using StockLab.Core.Models;
using StockLab.Core.Data.News;
using StockLab.Core.Data.LimitUp;
using StockLab.Core.Data.Sectors;
using StockLab.Core.Services;
using StockLab.Core.Storage;
using StockLab.UI.Common;
using StockLab.UI.Controls;

namespace StockLab.UI.ViewModels;

/// <summary>
///     持仓看板视图模型：维护持仓清单、可配置字段列、偏离率参数，并汇总组合收益。
/// </summary>
public class PortfolioViewModel : ViewModelBase
{
    private static readonly string[] DefaultColumns =
    {
        "code", "name", "shares", "cost", "price", "value",
        "profit", "profitRate", "profitBeforeMonth", "monthProfit", "deviation", "signal",
    };

    private readonly PortfolioService _service;

    private readonly Func<SourceOption> _sourceProvider;

    private readonly Action _requestSave;

    private readonly Func<string?> _settingsDirectory;

    private readonly List<HoldingInput> _holdings = new();

    private readonly Dictionary<string, BarSeries> _series = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, BarSeries> _riskBenchmark = new(StringComparer.OrdinalIgnoreCase);

    private bool _riskBusy;

    private readonly RealtimeQuoteService _realtime = new();

    private readonly DispatcherTimer _monitorTimer;

    private IReadOnlyList<SymbolInfo> _symbols = Array.Empty<SymbolInfo>();

    private PortfolioSnapshot? _snapshot;

    private bool _suppressColumnChange;

    private bool _suppressSave;

    private bool _isMonitoring;

    private bool _autoMonitor;

    private bool _isQuoteBusy;

    private int _intervalSeconds = 1;

    private string _quoteStatusText = "未开始监测";

    private string _sessionText = string.Empty;

    private string _editSymbol = string.Empty;

    private decimal? _editCost = 10m;

    private decimal? _editShares = 1000m;

    private decimal? _maPeriodValue = 20m;

    private decimal? _buyDeviationValue = -5m;

    private decimal? _sellDeviationValue = 5m;

    private bool _isBusy;

    private string _statusText = "就绪 · 添加持仓后点击「刷新行情」";

    private IBrush _statusBrush = Palette.Secondary;

    private string _summaryText = string.Empty;

    private string _sourceText = string.Empty;

    private bool _hasRows;

    private string _lastUpdatedText = string.Empty;

    /// <summary>设计器 / 预览用无参构造。</summary>
    public PortfolioViewModel()
        : this(() => new SourceOption("自动", DataSourceMode.Auto, null, string.Empty), () => { }, () => null, null)
    {
    }

    public PortfolioViewModel(
        Func<SourceOption> sourceProvider,
        Action requestSave,
        Func<string?> settingsDirectory,
        MarketDataService? market = null)
    {
        _service = new PortfolioService(market);
        _sourceProvider = sourceProvider;
        _requestSave = requestSave;
        _settingsDirectory = settingsDirectory;

        BuildColumns();

        RefreshCommand = new AsyncRelayCommand(_ => RefreshAsync(), _ => !IsBusy);
        SaveHoldingCommand = new AsyncRelayCommand(_ => SaveHoldingAsync(), _ => !IsBusy);
        RemoveHoldingCommand = new RelayCommand(_ => RemoveHolding(), _ => _holdings.Count > 0);
        ShowAllColumnsCommand = new RelayCommand(_ => SetAllColumns(true));
        ResetColumnsCommand = new RelayCommand(_ => ResetColumns());
        OpenSettingsFolderCommand = new RelayCommand(_ => OpenSettingsFolder());
        ToggleMonitorCommand = new RelayCommand(_ => ToggleMonitor());
        RefreshQuoteCommand = new AsyncRelayCommand(_ => RefreshQuoteAsync(), _ => !IsQuoteBusy);
        ReloadConfigCommand = new RelayCommand(_ => ReloadFromDisk());
        AnalyzeCommand = new AsyncRelayCommand(_ => AnalyzeAsync(null), _ => CanAnalyze);
        RunAiTaskCommand = new AsyncRelayCommand(p => RunTaskInChatAsync(p as AiTaskTemplate), _ => CanSendChat);
        SendChatCommand = new AsyncRelayCommand(_ => SendChatAsync(), _ => CanSendChat);
        AddWatchCommand = new AsyncRelayCommand(_ => AddWatchAsync());
        ConfirmImportCommand = new RelayCommand(_ => ConfirmImport());
        CancelImportCommand = new RelayCommand(_ => CancelImport());
        RemoveWatchCommand = new RelayCommand(RemoveWatch);
        OpenWatchCommand = new AsyncRelayCommand(p => OpenWatchAsync(p));
        RefreshSectorsCommand = new AsyncRelayCommand(_ => RefreshSectorsAsync());
        SetSectorSortCommand = new RelayCommand(p => SectorSortMode = p as string ?? "up");
        NewChatCommand = new RelayCommand(_ => StartNewChat());
        DeleteChatCommand = new RelayCommand(_ => DeleteCurrentChat());
        CancelChatCommand = new RelayCommand(_ => _chatCts?.Cancel());
        CancelAiCommand = new RelayCommand(_ => _aiCts?.Cancel());
        RefreshNewsCommand = new AsyncRelayCommand(_ => RefreshNewsAsync(), _ => !IsNewsBusy);
        OpenNewsCommand = new RelayCommand(OpenNews);
        SelectAllNewsCommand = new RelayCommand(_ => ToggleSelectAllNews());
        ToggleLayoutCommand = new RelayCommand(_ => IsLayoutOpen = !IsLayoutOpen);
        ResetLayoutCommand = new RelayCommand(_ => ResetLayout());
        MoveWidgetUpCommand = new RelayCommand(o =>
        {
            if (o is LayoutWidget w) MoveWidget(w, -1);
        });
        MoveWidgetDownCommand = new RelayCommand(o =>
        {
            if (o is LayoutWidget w) MoveWidget(w, 1);
        });
        ToggleWidgetVisibleCommand = new RelayCommand(o =>
        {
            if (o is LayoutWidget w) ToggleWidgetVisible(w);
        });
        ToggleThemeCommand = new RelayCommand(_ =>
        {
            ThemeManager.Toggle();
            OnPropertyChanged(nameof(ThemeButtonText));
            StatusText = ThemeManager.IsDark ? "已切换到黑夜主题" : "已切换到白天主题";
            StatusBrush = Palette.Accent;
            _requestSave();
        });
        RefreshDetailCommand = new RelayCommand(_ =>
        {
            if (!string.IsNullOrEmpty(_detailSymbol))
            {
                _ = LoadDetailAsync(_detailSymbol);
            }
        });
        SetRangeCommand = new RelayCommand(parameter =>
        {
            if (parameter is RangeOption option)
            {
                SetDetailRange(option);
            }
        });
        ToggleMaCommand = new RelayCommand(parameter =>
        {
            if (parameter is MaOption option)
            {
                ToggleDetailMa(option);
            }
        });

        BuildDetailOptions();

        _monitorTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(_intervalSeconds) };
        _monitorTimer.Tick += (_, _) => _ = RefreshQuoteAsync();

        RefreshPlaceholders();
    }

    // ==================== 命令 ====================

    /// <summary>重新拉取行情并计算。</summary>
    public AsyncRelayCommand RefreshCommand { get; }

    /// <summary>保存编辑器中的持仓（存在则更新，不存在则新增）。</summary>
    public AsyncRelayCommand SaveHoldingCommand { get; }

    /// <summary>删除编辑器中的标的持仓。</summary>
    public RelayCommand RemoveHoldingCommand { get; }

    /// <summary>显示全部字段。</summary>
    public RelayCommand ShowAllColumnsCommand { get; }

    /// <summary>恢复默认显示字段。</summary>
    public RelayCommand ResetColumnsCommand { get; }

    /// <summary>打开配置目录（桌面端）。</summary>
    public RelayCommand OpenSettingsFolderCommand { get; }

    /// <summary>开始 / 停止日间实时监测。</summary>
    public RelayCommand ToggleMonitorCommand { get; }

    /// <summary>立即抓取一次实时价。</summary>
    public AsyncRelayCommand RefreshQuoteCommand { get; }

    /// <summary>重新从磁盘读取配置。</summary>
    public RelayCommand ReloadConfigCommand { get; }

    /// <summary>切换白天 / 黑夜主题。</summary>
    public RelayCommand ToggleThemeCommand { get; }

    /// <summary>主题按钮文案。</summary>
    public string ThemeButtonText => ThemeManager.IsDark ? "☀ 白天" : "🌙 黑夜";

    /// <summary>可选的刷新间隔（秒）。</summary>
    public IReadOnlyList<int> IntervalOptions { get; } = new[] { 1, 2, 3, 5, 10, 30, 60 };

    /// <summary>是否正在日间监测。</summary>
    public bool IsMonitoring
    {
        get => _isMonitoring;
        private set
        {
            if (SetProperty(ref _isMonitoring, value))
            {
                OnPropertyChanged(nameof(MonitorButtonText));
                OnPropertyChanged(nameof(MonitorBadgeText));
            }
        }
    }

    /// <summary>监测按钮文案。</summary>
    public string MonitorButtonText => IsMonitoring ? "停止监测" : "开始监测";

    /// <summary>监测状态标签。</summary>
    public string MonitorBadgeText => IsMonitoring ? $"实时 · {_intervalSeconds}s" : "收盘价";

    /// <summary>实时行情状态（数据源 + 时间 / 失败原因）。</summary>
    public string QuoteStatusText
    {
        get => _quoteStatusText;
        private set => SetProperty(ref _quoteStatusText, value);
    }

    /// <summary>浮窗用：总浮动盈亏文本。</summary>
    public string TotalProfitText => _totalProfitText;

    /// <summary>浮窗用：今日盈亏文本。</summary>
    public string TotalDayText => _totalDayText;

    /// <summary>浮窗用：总盈亏颜色。</summary>
    public IBrush TotalProfitBrush => _totalProfitBrush;

    private string _totalProfitText = "—";

    private string _totalDayText = "—";

    private IBrush _totalProfitBrush = Palette.Secondary;

    /// <summary>交易时段说明。</summary>
    public string SessionText
    {
        get => _sessionText;
        private set => SetProperty(ref _sessionText, value);
    }

    /// <summary>刷新间隔（秒）。</summary>
    public int IntervalSeconds
    {
        get => _intervalSeconds;
        set
        {
            if (value <= 0 || !SetProperty(ref _intervalSeconds, value))
            {
                return;
            }

            _monitorTimer.Interval = TickInterval(value);
            OnPropertyChanged(nameof(MonitorBadgeText));
            if (!_suppressSave)
            {
                _requestSave();
            }
        }
    }

    /// <summary>抓取过程是否正在进行。</summary>
    public bool IsQuoteBusy
    {
        get => _isQuoteBusy;
        private set
        {
            if (SetProperty(ref _isQuoteBusy, value))
            {
                RefreshQuoteCommand.RaiseCanExecuteChanged();
            }
        }
    }

    // ==================== 数据 ====================

    public ObservableCollection<StatItem> Stats { get; } = new();

    public ObservableCollection<PortfolioColumn> Columns { get; } = new();

    public ObservableCollection<ColumnGroup> ColumnGroups { get; } = new();

    public ObservableCollection<PortfolioColumn> VisibleColumns { get; } = new();

    public ObservableCollection<HoldingRow> Rows { get; } = new();

    private int _selectedTabIndex;

    /// <summary>0 = 持仓，1 = 自选。</summary>
    public int SelectedTabIndex
    {
        get => _selectedTabIndex;
        set => SetProperty(ref _selectedTabIndex, value);
    }

    public ObservableCollection<PortfolioCell> TotalCells { get; } = new();

    // ==================== 编辑区 ====================

    public string EditSymbol
    {
        get => _editSymbol;
        set => SetProperty(ref _editSymbol, value);
    }

    public decimal? EditCost
    {
        get => _editCost;
        set => SetProperty(ref _editCost, value);
    }

    public decimal? EditShares
    {
        get => _editShares;
        set => SetProperty(ref _editShares, value);
    }

    public decimal? MaPeriodValue
    {
        get => _maPeriodValue;
        set
        {
            if (SetProperty(ref _maPeriodValue, value) && !_suppressSave)
            {
                _requestSave();
            }
        }
    }

    public decimal? BuyDeviationValue
    {
        get => _buyDeviationValue;
        set
        {
            if (SetProperty(ref _buyDeviationValue, value) && !_suppressSave)
            {
                _requestSave();
            }
        }
    }

    public decimal? SellDeviationValue
    {
        get => _sellDeviationValue;
        set
        {
            if (SetProperty(ref _sellDeviationValue, value) && !_suppressSave)
            {
                _requestSave();
            }
        }
    }

    // ==================== 状态 ====================

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                RefreshCommand.RaiseCanExecuteChanged();
                SaveHoldingCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public IBrush StatusBrush
    {
        get => _statusBrush;
        private set => SetProperty(ref _statusBrush, value);
    }

    public string SummaryText
    {
        get => _summaryText;
        private set => SetProperty(ref _summaryText, value);
    }

    public string SourceText
    {
        get => _sourceText;
        private set => SetProperty(ref _sourceText, value);
    }

    public string LastUpdatedText
    {
        get => _lastUpdatedText;
        private set => SetProperty(ref _lastUpdatedText, value);
    }

    /// <summary>配置文件路径提示。</summary>
    public string SettingsPathText
    {
        get => _settingsPathText;
        private set => SetProperty(ref _settingsPathText, value);
    }

    private string _settingsPathText = string.Empty;

    public bool HasRows
    {
        get => _hasRows;
        private set => SetProperty(ref _hasRows, value);
    }

    public string EmptyHint => "还没有持仓数据。在左侧填写代码、成本、数量后点「保存持仓」，再点「刷新行情」。";

    // ==================== 生命周期 ====================

    /// <summary>载入持久化配置（持仓、字段、偏离率参数）。</summary>
    // ==================== 卡片布局自定义（排序 / 显隐 / 重新添加） ====================
    private bool _isLayoutOpen;

    /// <summary>布局变化：视图据此重排 / 显隐卡片。</summary>
    public event Action? LayoutChanged;

    /// <summary>可自定义的卡片清单（顺序即显示顺序）。</summary>
    public ObservableCollection<LayoutWidget> LayoutWidgets { get; } = new();

    /// <summary>是否展开「自定义布局」面板。</summary>
    public bool IsLayoutOpen
    {
        get => _isLayoutOpen;
        set => SetProperty(ref _isLayoutOpen, value);
    }

    /// <summary>打开 / 收起自定义布局。</summary>
    public RelayCommand ToggleLayoutCommand { get; }

    /// <summary>恢复默认布局（全部显示 + 默认顺序）。</summary>
    public RelayCommand ResetLayoutCommand { get; }

    public RelayCommand MoveWidgetUpCommand { get; }

    public RelayCommand MoveWidgetDownCommand { get; }

    public RelayCommand ToggleWidgetVisibleCommand { get; }

    /// <summary>载入配置里的布局；没有配置时用默认顺序。</summary>
    public void ApplyLayoutSettings(IReadOnlyList<LayoutWidgetSetting>? saved)
    {
        var map = new Dictionary<string, LayoutWidgetSetting>(StringComparer.Ordinal);
        if (saved is not null)
        {
            foreach (var item in saved)
            {
                if (!string.IsNullOrEmpty(item.Id))
                {
                    map[item.Id] = item;
                }
            }
        }

        var ordered = new List<LayoutWidget>();
        foreach (var def in LayoutCatalog.Defaults)
        {
            map.TryGetValue(def.Id, out var setting);
            ordered.Add(new LayoutWidget
            {
                Id = def.Id,
                Title = def.Title,
                Group = def.Group,
                Hint = def.Hint,
                IsVisible = setting?.Visible ?? true,
                Order = setting?.Order ?? ordered.Count,
            });
        }

        // 配置里自带顺序时按它排，未知卡片保持在后
        ordered = ordered
            .OrderBy(w => map.TryGetValue(w.Id, out var s) ? s.Order : int.MaxValue)
            .ToList();

        LayoutWidgets.Clear();
        for (var i = 0; i < ordered.Count; i++)
        {
            var widget = ordered[i];
            widget.Order = i;
            widget.UpCommand = MoveWidgetUpCommand;
            widget.DownCommand = MoveWidgetDownCommand;
            widget.ToggleCommand = ToggleWidgetVisibleCommand;
            LayoutWidgets.Add(widget);
        }

        LayoutChanged?.Invoke();
    }

    /// <summary>导出当前布局（供保存到配置）。</summary>
    public List<LayoutWidgetSetting> ExportLayout()
    {
        var list = new List<LayoutWidgetSetting>(LayoutWidgets.Count);
        for (var i = 0; i < LayoutWidgets.Count; i++)
        {
            var widget = LayoutWidgets[i];
            list.Add(new LayoutWidgetSetting { Id = widget.Id, Visible = widget.IsVisible, Order = i });
        }

        return list;
    }

    private void ToggleWidgetVisible(LayoutWidget widget)
    {
        widget.IsVisible = !widget.IsVisible;
        LayoutChanged?.Invoke();
        StatusText = widget.IsVisible ? $"已显示「{widget.Title}」" : $"已隐藏「{widget.Title}」，可在右上方重新添加";
        StatusBrush = Palette.Secondary;
        _requestSave();
    }

    private void MoveWidget(LayoutWidget widget, int delta)
    {
        var index = LayoutWidgets.IndexOf(widget);
        var target = index + delta;
        if (index < 0 || target < 0 || target >= LayoutWidgets.Count)
        {
            return;
        }

        LayoutWidgets.Move(index, target);
        for (var i = 0; i < LayoutWidgets.Count; i++)
        {
            LayoutWidgets[i].Order = i;
        }

        LayoutChanged?.Invoke();
        _requestSave();
    }

    private void ResetLayout()
    {
        ApplyLayoutSettings(null);
        StatusText = "已恢复默认布局";
        StatusBrush = Palette.Secondary;
        _requestSave();
    }

    public void Initialize(PortfolioSettings settings)
    {
        _holdings.Clear();

        foreach (var entry in settings.Holdings)
        {
            if (!SymbolParser.TryParse(entry.Symbol, out var info, out _))
            {
                continue;
            }

            _holdings.Add(new HoldingInput
            {
                Symbol = info.TencentId,
                Name = entry.Name,
                Cost = entry.Cost,
                Shares = entry.Shares,
            });
        }

        _suppressSave = true;
        MaPeriodValue = settings.MaPeriod;
        BuyDeviationValue = (decimal)settings.BuyDeviation;
        SellDeviationValue = (decimal)settings.SellDeviation;
        IntervalSeconds = settings.RealtimeIntervalSeconds > 0 ? settings.RealtimeIntervalSeconds : 1;
        _suppressSave = false;
        _autoMonitor = settings.RealtimeEnabled;

        var visible = settings.VisibleColumns is { Count: > 0 } ? settings.VisibleColumns : DefaultColumns.ToList();

        _suppressColumnChange = true;
        foreach (var column in Columns)
        {
            column.IsVisible = visible.Contains(column.Key);
        }

        _suppressColumnChange = false;
        RebuildVisibleColumns();
        UpdateEditHint();

        var directory = _settingsDirectory();
        SettingsPathText = string.IsNullOrWhiteSpace(directory)
            ? "当前平台不支持本地保存，配置仅在本次运行内有效"
            : $"配置目录：{directory}";

        StatusText = _holdings.Count > 0
            ? $"已加载 {_holdings.Count} 只持仓 · {directory}"
            : $"配置文件里没有持仓（{directory}）· 左侧录入后保存即可";
        StatusBrush = _holdings.Count > 0 ? Palette.Accent : Palette.Warn;
    }

    /// <summary>重新从磁盘读取配置（手工改过 settings.json 后不必重启）。</summary>
    public void ReloadFromDisk()
    {
        var directory = _settingsDirectory();
        if (string.IsNullOrWhiteSpace(directory))
        {
            StatusText = "当前平台没有本地配置文件";
            StatusBrush = Palette.Warn;
            return;
        }

        var store = new SettingsStore(directory);
        var settings = store.Load();

        Initialize(settings.Portfolio ?? new PortfolioSettings());

        StatusText = _holdings.Count > 0
            ? $"已重新读取配置 · {_holdings.Count} 只持仓"
            : "已重新读取配置，但文件里没有持仓";
        StatusBrush = _holdings.Count > 0 ? Palette.Accent : Palette.Warn;

        _ = RefreshAsync();
    }

    /// <summary>导出当前配置，交给主视图模型统一保存。</summary>
    public PortfolioSettings CollectSettings()
    {
        var options = BuildOptions();
        return new PortfolioSettings
        {
            MaPeriod = options.MaPeriod,
            BuyDeviation = options.BuyDeviation,
            SellDeviation = options.SellDeviation,
            VisibleColumns = Columns.Where(c => c.IsVisible).Select(c => c.Key).ToList(),
            RealtimeEnabled = IsMonitoring,
            RealtimeIntervalSeconds = IntervalSeconds,
            Holdings = _holdings
                .Select(h => new HoldingEntry { Symbol = h.Symbol, Name = h.Name, Cost = h.Cost, Shares = h.Shares })
                .ToList(),
        };
    }

    private PortfolioOptions BuildOptions() => new()
    {
        MaPeriod = (int)(MaPeriodValue ?? 20m),
        BuyDeviation = (double)(BuyDeviationValue ?? -5m),
        SellDeviation = (double)(SellDeviationValue ?? 5m),
    };

    // ==================== 列定义 ====================

    private void BuildColumns()
    {
        Add("code", "代码", 76, TextAlignment.Left, "基础", "标的代码");
        Add("name", "名称", 118, TextAlignment.Left, "基础", "标的名");
        Add("cost", "成本", 76, TextAlignment.Right, "基础", "你录入的每股成本价");
        Add("shares", "数量", 84, TextAlignment.Right, "基础", "你录入的持有数量");
        Add("price", "现价", 76, TextAlignment.Right, "基础", "最新交易日收盘价");
        Add("value", "市值", 100, TextAlignment.Right, "基础", "现价 × 数量");
        Add("costValue", "成本额", 100, TextAlignment.Right, "基础", "成本价 × 数量");

        Add("profit", "盈亏", 96, TextAlignment.Right, "收益", "（现价 − 成本）× 数量，持有至今的浮动盈亏");
        Add("profitRate", "盈亏率", 78, TextAlignment.Right, "收益", "盈亏 ÷ 成本额");
        Add("profitBeforeMonth", "上月前累计", 100, TextAlignment.Right, "收益", "总盈亏 − 本月浮动，即买入至上月最后一个交易日的累计");
        Add("dayProfit", "今日盈亏", 96, TextAlignment.Right, "收益", "（现价 − 上一交易日收盘）× 数量");
        Add("dayChange", "日涨幅", 76, TextAlignment.Right, "收益", "现价 ÷ 上一交易日收盘 − 1");
        Add("monthProfit", "本月浮动", 96, TextAlignment.Right, "收益", "（现价 − 上月最后一个交易日收盘）× 数量，只反映本月价格变化");
        Add("monthChange", "月涨幅", 76, TextAlignment.Right, "收益", "现价 ÷ 上月最后一个交易日收盘 − 1");
        Add("monthBase", "月基准价", 88, TextAlignment.Right, "收益", "上月最后一个交易日的收盘价，本月浮动的计算基准");

        Add("r5", "5 日", 68, TextAlignment.Right, "周期", "近 5 个交易日涨跌幅");
        Add("r10", "10 日", 68, TextAlignment.Right, "周期", "近 10 个交易日涨跌幅");
        Add("r20", "20 日", 68, TextAlignment.Right, "周期", "近 20 个交易日涨跌幅");
        Add("r60", "60 日", 68, TextAlignment.Right, "周期", "近 60 个交易日涨跌幅");

        Add("volume", "成交量", 92, TextAlignment.Right, "量能", "最新交易日成交量（原始单位，各数据源可能不同）");
        Add("avgVolume", "5 日均量", 92, TextAlignment.Right, "量能", "前 5 个交易日的平均成交量（不含当日）");
        Add("volumeRatio", "量比", 66, TextAlignment.Right, "量能", "当日成交量 ÷ 前 5 日均量");

        Add("deviation", "偏离率", 78, TextAlignment.Right, "偏离率", "（现价 − MA N）/ MA N × 100，N 可在左侧配置");
        Add("ma", "均线值", 80, TextAlignment.Right, "偏离率", "配置周期 N 的收盘价简单移动平均");
        Add("signal", "信号", 74, TextAlignment.Center, "偏离率", "偏离率 ≤ 买入阈值为买入区；≥ 卖出阈值为卖出区");

        Add("weight", "仓位", 68, TextAlignment.Right, "其他", "个股市值 ÷ 组合总市值");

        foreach (var group in Columns.GroupBy(c => c.Group))
        {
            ColumnGroups.Add(new ColumnGroup { Title = group.Key, Columns = group.ToList() });
        }
    }

    private void Add(string key, string title, double width, TextAlignment alignment, string group, string hint = "")
    {
        var column = new PortfolioColumn
        {
            Key = key,
            Title = title,
            Width = width,
            Alignment = alignment,
            Group = group,
            Hint = hint,
        };

        column.PropertyChanged += OnColumnChanged;
        Columns.Add(column);
    }

    private void OnColumnChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(PortfolioColumn.IsVisible) || _suppressColumnChange)
        {
            return;
        }

        RebuildVisibleColumns();
        RebuildRows();
        _requestSave();
    }

    private void RebuildVisibleColumns()
    {
        VisibleColumns.Clear();
        foreach (var column in Columns.Where(c => c.IsVisible))
        {
            VisibleColumns.Add(column);
        }
    }

    private void SetAllColumns(bool visible)
    {
        _suppressColumnChange = true;
        foreach (var column in Columns)
        {
            column.IsVisible = visible;
        }

        _suppressColumnChange = false;
        RebuildVisibleColumns();
        RebuildRows();
        _requestSave();
    }

    private void ResetColumns()
    {
        _suppressColumnChange = true;
        foreach (var column in Columns)
        {
            column.IsVisible = DefaultColumns.Contains(column.Key);
        }

        _suppressColumnChange = false;
        RebuildVisibleColumns();
        RebuildRows();
        _requestSave();
    }

    // ==================== 刷新与计算 ====================

    /// <summary>拉取行情并重算整个组合。</summary>
    public async Task RefreshAsync()
    {
        if (IsBusy)
        {
            return;
        }

        if (_holdings.Count == 0)
        {
            StatusText = "还没有持仓，请先在左侧添加";
            StatusBrush = Palette.Warn;
            return;
        }

        IsBusy = true;
        StatusText = $"正在获取 {_holdings.Count} 只标的的行情…";
        StatusBrush = Palette.Warn;
        var stopwatch = Stopwatch.StartNew();

        try
        {
            var source = _sourceProvider();
            var result = await _service
                .BuildDetailedAsync(_holdings, BuildOptions(), source.Mode, source.ProviderId)
                .ConfigureAwait(true);

            stopwatch.Stop();

            // 缓存日线：盘中实时刷新只换价格，用这份日线在本地重算均线 / 周期 / 月基准
            _series.Clear();
            foreach (var pair in result.Series)
            {
                _series[pair.Key] = pair.Value;
            }

            RebuildSymbols();
            ApplySnapshot(result.Snapshot, stopwatch.Elapsed);
        }
        catch (Exception ex)
        {
            AppLog.Error("持仓刷新失败", ex);
            StatusText = "刷新失败：" + ex.Message;
            StatusBrush = Palette.Up;
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ApplySnapshot(PortfolioSnapshot snapshot, TimeSpan elapsed)
    {
        _snapshot = snapshot;

        Render(snapshot);

        SourceText = snapshot.IsDemo
            ? $"{snapshot.SourceName}（离线演示）"
            : snapshot.SourceName;
        LastUpdatedText = $"更新于 {DateTime.Now:HH:mm:ss} · 耗时 {elapsed.TotalMilliseconds:0} ms";

        var errorCount = snapshot.Holdings.Count(h => h.HasError);
        StatusText = errorCount == 0
            ? $"已更新 · {snapshot.Holdings.Count} 只标的 · 行情日 {Format.Date(snapshot.Totals.AsOf)}"
            : $"已更新 · {snapshot.Holdings.Count - errorCount} 只成功，{errorCount} 只失败（见表内提示）";
        StatusBrush = errorCount == 0 ? Palette.Accent : Palette.Warn;

        if (snapshot.Messages.Count > 0)
        {
            StatusText += " · " + snapshot.Messages[0];
        }

        SyncHoldingNames(snapshot);

        // 首次进入时自动展示第一只有效持仓的 K 线，避免详情区空着
        if (string.IsNullOrEmpty(_detailSymbol))
        {
            var first = snapshot.Holdings.FirstOrDefault(h => !h.HasError);
            if (first is not null)
            {
                _ = LoadDetailAsync(first.Symbol);
            }
        }
    }

    /// <summary>把行情里取到的名称回填到持仓（自选股同步会用到）。</summary>
    private void SyncHoldingNames(PortfolioSnapshot snapshot)
    {
        var changed = false;

        foreach (var metric in snapshot.Holdings)
        {
            if (metric.HasError || string.IsNullOrWhiteSpace(metric.Name))
            {
                continue;
            }

            var holding = _holdings.FirstOrDefault(h =>
                string.Equals(h.Symbol, metric.Symbol, StringComparison.OrdinalIgnoreCase));

            if (holding is not null && !string.Equals(holding.Name, metric.Name, StringComparison.Ordinal))
            {
                holding.Name = metric.Name;
                changed = true;
            }
        }

        if (changed)
        {
            HoldingsChanged?.Invoke(this, EventArgs.Empty);
            _requestSave();
        }
    }

    /// <summary>
    ///     把快照渲染成 KPI、汇总句与表格（收盘全量刷新与盘中实时刷新共用同一套渲染逻辑）。
    /// </summary>
    private void Render(PortfolioSnapshot snapshot)
    {
        var totals = snapshot.Totals;
        var monthBaseDate = snapshot.Holdings
            .Where(h => !h.HasError && h.MonthBaseDate != default)
            .Select(h => h.MonthBaseDate)
            .DefaultIfEmpty(default)
            .Max();

        var stats = new (string Label, string Value, string Sub, IBrush ValueBrush, IBrush AccentBrush)[]
        {
            ("总市值", Format.Money(totals.MarketValue), $"持仓 {totals.Count} 只 · 失败 {totals.ErrorCount} 只", Palette.Text,
                Palette.Accent),
            ("总成本", Format.Money(totals.CostValue), "按录入成本价计算", Palette.Text, Palette.Muted),
            ("总盈亏", SignedMoney(totals.Profit), $"收益率 {Format.Percent(totals.ProfitRate)}", Palette.Tone(totals.Profit),
                Palette.Tone(totals.Profit)),
            ("今日盈亏", SignedMoney(totals.DayProfit), $"日涨幅 {Format.Percent(totals.DayChangeRate)}",
                Palette.Tone(totals.DayProfit), Palette.Warn),
            ("本月至今", SignedMoney(totals.MonthProfit),
                $"较 {Format.Date(monthBaseDate)} 收盘 · {Format.Percent(totals.MonthChangeRate)}",
                Palette.Tone(totals.MonthProfit), Palette.Violet),
            ("涨跌分布", $"{totals.UpCount} ↑  {totals.DownCount} ↓", $"行情日 {Format.Date(totals.AsOf)}", Palette.Text,
                Palette.Accent),
        };

        // 就地更新 KPI：不重建卡片控件（每秒刷新时不闪、不卡）
        if (Stats.Count != stats.Length)
        {
            Stats.Clear();
            foreach (var _ in stats)
            {
                Stats.Add(new StatItem());
            }
        }

        for (var i = 0; i < stats.Length; i++)
        {
            Stats[i].Label = stats[i].Label;
            Stats[i].Value = stats[i].Value;
            Stats[i].Sub = stats[i].Sub;
            Stats[i].ValueBrush = stats[i].ValueBrush;
            Stats[i].AccentBrush = stats[i].AccentBrush;
        }

        SummaryText = $"{totals.Count} 只持仓 · 总盈亏 {SignedMoney(totals.Profit)}（{Format.Percent(totals.ProfitRate)}）· "
                      + $"今日 {SignedMoney(totals.DayProfit)} · 本月 {SignedMoney(totals.MonthProfit)}";

        _totalProfitText = SignedMoney(totals.Profit);
        _totalDayText = $"今日 {SignedMoney(totals.DayProfit)}";
        _totalProfitBrush = Palette.Tone(totals.Profit);
        OnPropertyChanged(nameof(TotalProfitText), nameof(TotalDayText), nameof(TotalProfitBrush));

        BuildRows(snapshot);
        if (Sectors.Count == 0)
        {
            _ = RefreshSectorsAsync();
        }

        _ = RefreshOverviewAsync();
        _ = UpdateRiskAsync();
        BuildTotals(snapshot);
    }

    /// <summary>持仓发生变化（增删改）后触发，供自选股 / 回测页同步。</summary>
    public event EventHandler? HoldingsChanged;

    /// <summary>当前持仓的代码与名称（供自选股同步）。</summary>
    public IReadOnlyList<(string Symbol, string Name)> GetHoldings() =>
        _holdings.Select(h => (h.Symbol, h.Name ?? string.Empty)).ToList();

    /// <summary>按代码删除一条持仓（供回测页删除自选股时联动）。</summary>
    public bool RemoveHoldingBySymbol(string symbol)
    {
        var existing =
            _holdings.FirstOrDefault(h => string.Equals(h.Symbol, symbol, StringComparison.OrdinalIgnoreCase));
        if (existing is null)
        {
            return false;
        }

        _holdings.Remove(existing);
        _requestSave();
        HoldingsChanged?.Invoke(this, EventArgs.Empty);
        _ = RefreshAsync();
        return true;
    }

    /// <summary>重命名持仓（取到真实名称后回填）。</summary>
    public void SetHoldingName(string symbol, string name)
    {
        var existing =
            _holdings.FirstOrDefault(h => string.Equals(h.Symbol, symbol, StringComparison.OrdinalIgnoreCase));
        if (existing is null || string.Equals(existing.Name, name, StringComparison.Ordinal))
        {
            return;
        }

        existing.Name = name;
        _requestSave();
    }

    /// <summary>打开配置文件所在目录，方便备份 / 手工编辑。</summary>
    private void OpenSettingsFolder()
    {
        var directory = _settingsDirectory();
        if (string.IsNullOrWhiteSpace(directory))
        {
            StatusText = "当前平台没有本地配置文件目录";
            StatusBrush = Palette.Warn;
            return;
        }

        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(directory!)
            {
                UseShellExecute = true,
            });

            StatusText = $"已打开配置目录：{directory}";
            StatusBrush = Palette.Accent;
        }
        catch (Exception ex)
        {
            AppLog.Error("打开配置目录失败", ex);
            StatusText = $"无法自动打开，请手动访问：{directory}";
            StatusBrush = Palette.Warn;
        }
    }

    private readonly Dictionary<string, HoldingRow> _rowCache = new(StringComparer.OrdinalIgnoreCase);

    private string _rowLayoutKey = string.Empty;

    /// <summary>
    ///     重建持仓表：行对象按代码缓存复用，只更新文案与颜色。
    ///     （盘中每秒刷新时不再销毁 / 重建控件，避免卡顿与闪烁）
    /// </summary>
    /// <summary>风险指标（基于当前持仓份额 + 近 250 个交易日的收盘价反推，无需成交台账）。</summary>
    public ObservableCollection<StatItem> RiskItems { get; } = new();

    /// <summary>风险指标说明。</summary>
    public string RiskCaption { get; private set; } = "基于近 250 个交易日与当前持仓份额测算";

    private async Task UpdateRiskAsync()
    {
        if (_riskBusy || _series.Count == 0 || _holdings.Count == 0)
        {
            return;
        }

        _riskBusy = true;
        try
        {
            var inputs = new List<(double Shares, BarSeries Series)>();
            foreach (var holding in _holdings)
            {
                if (SymbolParser.TryParse(holding.Symbol, out var info, out _)
                    && _series.TryGetValue(info.TencentId, out var series))
                {
                    inputs.Add((holding.Shares, series));
                }
            }

            // 基准：沪深300（取不到就不算 Beta）
            BarSeries? benchmark = null;
            try
            {
                var indexSymbol = SymbolParser.TryParse("sh000300", out var bench, out _) ? bench : null;
                if (indexSymbol is not null)
                {
                    if (!_riskBenchmark.TryGetValue(indexSymbol.TencentId, out benchmark))
                    {
                        benchmark = await _service.LoadSeriesAsync(indexSymbol).ConfigureAwait(true);
                        if (benchmark is not null)
                        {
                            _riskBenchmark[indexSymbol.TencentId] = benchmark;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                AppLog.Error("加载基准指数失败", ex);
            }

            var metrics = PortfolioRiskCalculator.Compute(inputs, benchmark);
            if (metrics is null)
            {
                RiskItems.Clear();
                RiskCaption = "历史数据不足，无法测算风险指标";
                return;
            }

            var rows = new (string Label, string Value, string Sub, IBrush Brush)[]
            {
                ("区间收益", Format.Percent(metrics.PeriodReturn), $"{metrics.From:MM-dd} → {metrics.To:MM-dd} · {metrics.SampleDays} 个交易日", Palette.Tone(metrics.PeriodReturn)),
                ("年化收益", Format.Percent(metrics.AnnualReturn), "按 250 交易日折算", Palette.Tone(metrics.AnnualReturn)),
                ("年化波动", Format.Percent(metrics.AnnualVolatility), "日收益标准差 × √250", Palette.Warn),
                ("最大回撤", Format.Percent(metrics.MaxDrawdown), "窗口内峰值到谷底", Palette.Down),
                ("夏普比率", metrics.Sharpe.ToString("0.00"), $"无风险利率 {PortfolioRiskCalculator.RiskFreeRate:P0}", Palette.Tone(metrics.Sharpe)),
                ("Beta / 相关", $"{metrics.Beta:0.00} / {metrics.Correlation:0.00}", "相对沪深300", Palette.Violet),
            };

            if (RiskItems.Count != rows.Length)
            {
                RiskItems.Clear();
                foreach (var _ in rows)
                {
                    RiskItems.Add(new StatItem());
                }
            }

            for (var i = 0; i < rows.Length; i++)
            {
                RiskItems[i].Label = rows[i].Label;
                RiskItems[i].Value = rows[i].Value;
                RiskItems[i].Sub = rows[i].Sub;
                RiskItems[i].ValueBrush = rows[i].Brush;
                RiskItems[i].AccentBrush = rows[i].Brush;
            }

            RiskCaption = $"基于 {metrics.From:yyyy-MM-dd} → {metrics.To:yyyy-MM-dd} 的 {metrics.SampleDays} 个交易日、当前持仓份额测算";
            _lastRisk = metrics;
        }
        catch (Exception ex)
        {
            AppLog.Error("计算风险指标失败", ex);
        }
        finally
        {
            _riskBusy = false;
        }
    }
    private void BuildRows(PortfolioSnapshot snapshot)
    {
        var layoutKey = string.Join("|", VisibleColumns.Select(c => c.Key));
        var layoutChanged = !string.Equals(layoutKey, _rowLayoutKey, StringComparison.Ordinal);

        var alive = new HashSet<string>(snapshot.Holdings.Select(h => h.Symbol), StringComparer.OrdinalIgnoreCase);
        foreach (var stale in _rowCache.Keys.Where(k => !alive.Contains(k)).ToList())
        {
            _rowCache.Remove(stale);
        }

        var ordered = new List<HoldingRow>(snapshot.Holdings.Count);

        foreach (var holding in snapshot.Holdings)
        {
            if (!_rowCache.TryGetValue(holding.Symbol, out var row)
                || row.Cells.Count != VisibleColumns.Count
                || layoutChanged)
            {
                row = new HoldingRow { Symbol = holding.Symbol };
                row.Cells.Clear();
                foreach (var column in VisibleColumns)
                {
                    row.Cells.Add(new PortfolioCell { Width = column.Width, Alignment = column.Alignment });
                }

                _rowCache[holding.Symbol] = row;
            }

            row.Name = holding.Name;
            row.Cost = holding.Cost;
            row.Shares = holding.Shares;
            row.PriceText = holding.HasError ? "—" : Format.Price(holding.Price);
            row.ChangeText = holding.HasError ? "—" : Format.Percent(holding.DayChange);
            row.ChangeBrush = holding.HasError ? Palette.Secondary : Palette.Tone(holding.DayChange);
            row.ProfitText = holding.HasError ? "—" : SignedMoney(holding.Profit);
            row.ProfitBrush = holding.HasError ? Palette.Secondary : Palette.Tone(holding.Profit);
            row.DeviationText = holding.HasError ? "—" : Format.Deviation(holding.Deviation);
            row.DeviationBrush = holding.HasError ? Palette.Secondary : Palette.Tone(holding.Deviation);
            row.IsLive = holding.IsLive;

            for (var i = 0; i < VisibleColumns.Count; i++)
            {
                var column = VisibleColumns[i];
                var cell = row.Cells[i];

                if (holding.HasError)
                {
                    cell.Text = column.Key switch
                    {
                        "code" => holding.ShortCode,
                        "name" => holding.Name,
                        "cost" => Format.Price(holding.Cost),
                        "shares" => holding.Shares.ToString("N0"),
                        "signal" => "取数失败",
                        _ => "—",
                    };
                    cell.Brush = column.Key is "signal" or "name" ? Palette.Up : Palette.Secondary;
                }
                else
                {
                    var content = MakeCell(column, holding);
                    cell.Text = content.Text;
                    cell.Brush = content.Brush;
                }
            }

            ordered.Add(row);
        }

        _rowLayoutKey = layoutKey;

        var sameOrder = Rows.Count == ordered.Count;
        if (sameOrder)
        {
            for (var i = 0; i < ordered.Count; i++)
            {
                if (!ReferenceEquals(Rows[i], ordered[i]))
                {
                    sameOrder = false;
                    break;
                }
            }
        }

        if (!sameOrder)
        {
            Rows.Clear();
            foreach (var row in ordered)
            {
                Rows.Add(row);
            }
        }

        HasRows = Rows.Count > 0;
    }

    private void RebuildRows()
    {
        if (_snapshot is null)
        {
            return;
        }

        BuildRows(_snapshot);
        BuildTotals(_snapshot);
    }

    private readonly List<PortfolioCell> _totalCache = new();

    private string _totalLayoutKey = string.Empty;

    /// <summary>合计行同样复用单元格，只改文本与颜色。</summary>
    private void BuildTotals(PortfolioSnapshot snapshot)
    {
        var layoutKey = string.Join("|", VisibleColumns.Select(c => c.Key));

        if (!string.Equals(layoutKey, _totalLayoutKey, StringComparison.Ordinal)
            || _totalCache.Count != VisibleColumns.Count)
        {
            TotalCells.Clear();
            _totalCache.Clear();

            foreach (var column in VisibleColumns)
            {
                var cell = new PortfolioCell { Width = column.Width, Alignment = column.Alignment };
                _totalCache.Add(cell);
                TotalCells.Add(cell);
            }

            _totalLayoutKey = layoutKey;
        }

        var totals = snapshot.Totals;

        for (var i = 0; i < VisibleColumns.Count; i++)
        {
            var (text, brush) = VisibleColumns[i].Key switch
            {
                "code" => ("合计", Palette.Text),
                "name" => ($"{totals.Count} 只", Palette.Secondary),
                "value" => (Format.Money(totals.MarketValue), Palette.Text),
                "costValue" => (Format.Money(totals.CostValue), Palette.Text),
                "profit" => (SignedMoney(totals.Profit), Palette.Tone(totals.Profit)),
                "profitRate" => (Format.Percent(totals.ProfitRate), Palette.Tone(totals.ProfitRate)),
                "profitBeforeMonth" => (SignedMoney(totals.Profit - totals.MonthProfit),
                    Palette.Tone(totals.Profit - totals.MonthProfit)),
                "monthBase" => ("—", Palette.Secondary),
                "dayProfit" => (SignedMoney(totals.DayProfit), Palette.Tone(totals.DayProfit)),
                "dayChange" => (Format.Percent(totals.DayChangeRate), Palette.Tone(totals.DayChangeRate)),
                "monthProfit" => (SignedMoney(totals.MonthProfit), Palette.Tone(totals.MonthProfit)),
                "monthChange" => (Format.Percent(totals.MonthChangeRate), Palette.Tone(totals.MonthChangeRate)),
                "weight" => ("100%", Palette.Secondary),
                _ => ("", Palette.Text),
            };

            _totalCache[i].Text = text;
            _totalCache[i].Brush = brush;
        }
    }

    private PortfolioCell MakeCell(PortfolioColumn column, HoldingMetrics holding)
    {
        var (text, brush) = column.Key switch
        {
            "code" => (holding.ShortCode, Palette.Text),
            "name" => (holding.Name, Palette.Secondary),
            "cost" => (Format.Price(holding.Cost), Palette.Text),
            "shares" => (holding.Shares.ToString("N0"), Palette.Secondary),
            "price" => (Format.Price(holding.Price), Palette.Text),
            "value" => (Format.Money(holding.MarketValue), Palette.Text),
            "costValue" => (Format.Money(holding.CostValue), Palette.Secondary),
            "profit" => (SignedMoney(holding.Profit), Palette.Tone(holding.Profit)),
            "profitRate" => (Format.Percent(holding.ProfitRate), Palette.Tone(holding.ProfitRate)),
            "profitBeforeMonth" => (SignedMoney(holding.ProfitBeforeMonth), Palette.Tone(holding.ProfitBeforeMonth)),
            "monthBase" => (Format.Price(holding.MonthBasePrice), Palette.Secondary),
            "dayProfit" => (SignedMoney(holding.DayProfit), Palette.Tone(holding.DayProfit)),
            "dayChange" => (Format.Percent(holding.DayChange), Palette.Tone(holding.DayChange)),
            "monthProfit" => (SignedMoney(holding.MonthProfit), Palette.Tone(holding.MonthProfit)),
            "monthChange" => (Format.Percent(holding.MonthChange), Palette.Tone(holding.MonthChange)),
            "r5" => (PeriodText(holding, 0), Palette.Tone(PeriodValue(holding, 0))),
            "r10" => (PeriodText(holding, 1), Palette.Tone(PeriodValue(holding, 1))),
            "r20" => (PeriodText(holding, 2), Palette.Tone(PeriodValue(holding, 2))),
            "r60" => (PeriodText(holding, 3), Palette.Tone(PeriodValue(holding, 3))),
            "volume" => (FormatVolume(holding.Volume), Palette.Secondary),
            "avgVolume" => (FormatVolume(holding.AvgVolume5), Palette.Secondary),
            "volumeRatio" => (Format.Number(holding.VolumeRatio, 2), VolumeRatioBrush(holding.VolumeRatio)),
            "deviation" => (Format.Deviation(holding.Deviation), Palette.Tone(holding.Deviation)),
            "ma" => (Format.Price(holding.MaValue), Palette.Secondary),
            "signal" => (holding.Signal, SignalBrush(holding.Signal)),
            "weight" => (Format.PercentPlain(holding.Weight, 1), Palette.Secondary),
            _ => ("—", Palette.Secondary),
        };

        return new PortfolioCell
        {
            Text = text,
            Width = column.Width,
            Alignment = column.Alignment,
            Brush = brush,
        };
    }

    private static string PeriodText(HoldingMetrics holding, int index)
    {
        if (index < 0 || index >= holding.PeriodReturns.Length || holding.PeriodReturns[index] is not { } value)
        {
            return "—";
        }

        return Format.Percent(value);
    }

    private static double PeriodValue(HoldingMetrics holding, int index) =>
        index >= 0 && index < holding.PeriodReturns.Length ? holding.PeriodReturns[index] ?? 0d : 0d;

    private static IBrush SignalBrush(string signal) => signal switch
    {
        "买入区" => Palette.Down,
        "卖出区" => Palette.Up,
        _ => Palette.Secondary,
    };

    private static IBrush VolumeRatioBrush(double ratio) =>
        ratio >= 2d ? Palette.Up : ratio <= 0.6d && ratio > 0d ? Palette.Down : Palette.Secondary;

    private static string SignedMoney(double value) => (value >= 0 ? "+" : "-") + Format.Money(Math.Abs(value));

    private static string FormatVolume(double value)
    {
        if (value >= 1e8)
        {
            return (value / 1e8).ToString("0.00") + " 亿";
        }

        if (value >= 1e4)
        {
            return (value / 1e4).ToString("0.0") + " 万";
        }

        return value.ToString("N0");
    }

    // ==================== 日间监测 ====================

    // ==================== AI 分析当前持仓 ====================

    private readonly AiChatService _ai = new();

    private AiSettings _aiSettings = new();

    private RiskMetrics? _lastRisk;

    private CancellationTokenSource? _aiCts;

    private bool _isAiBusy;

    private string _aiResult = string.Empty;

    private string _aiStatus = string.Empty;

    private AiProviderSetting? _selectedAiProvider;

    private string _aiTaskTitle = "AI 分析持仓";

    /// <summary>当前配置里的可选服务商（主窗口直接切换）。</summary>
    public ObservableCollection<AiProviderSetting> AiProviders { get; } = new();

    /// <summary>当前选中的服务商。</summary>
    public AiProviderSetting? SelectedAiProvider
    {
        get => _selectedAiProvider;
        set
        {
            if (SetProperty(ref _selectedAiProvider, value) && value is not null)
            {
                _aiSettings.ActiveId = value.Id;
                OnPropertyChanged(nameof(AiProviderSummary));
                _requestSave();
            }
        }
    }

    /// <summary>当前服务商摘要。</summary>
    public string AiProviderSummary => _selectedAiProvider is { } provider
        ? $"{provider.Name} · {provider.Model}"
        : "未配置";

    /// <summary>内置任务模板（持仓体检 / 交易计划 / 单标的点评 / 收盘复盘 / 消息面解读）。</summary>
    public IReadOnlyList<AiTaskTemplate> AiTasks => AiTaskCatalog.All;

    /// <summary>执行指定任务。</summary>
    public AsyncRelayCommand RunAiTaskCommand { get; private set; } = null!;

    // ==================== 涨停 / 异动推演 ====================

    private string _limitUpTitle = "涨停分析";

    private string _limitUpRule = "选中一只标的后显示";

    private string _limitUpSummary = string.Empty;

    /// <summary>推演表（未来 10 个交易日）。</summary>
    public ObservableCollection<LimitUpRow> LimitUpRows { get; } = new();

    public string LimitUpTitle
    {
        get => _limitUpTitle;
        private set => SetProperty(ref _limitUpTitle, value);
    }

    public string LimitUpRule
    {
        get => _limitUpRule;
        private set => SetProperty(ref _limitUpRule, value);
    }

    public string LimitUpSummary
    {
        get => _limitUpSummary;
        private set => SetProperty(ref _limitUpSummary, value);
    }

    /// <summary>按选中标的的昨收推演未来 10 日涨停与异动阈值。</summary>
    private void UpdateLimitUpAnalysis(string symbol, string name, double prevClose)
    {
        LimitUpRows.Clear();

        if (prevClose <= 0)
        {
            LimitUpTitle = "涨停分析";
            LimitUpRule = "等待行情（需要昨收价）";
            LimitUpSummary = string.Empty;
            return;
        }

        var analysis = LimitUpAnalyzer.Analyze(symbol, name, prevClose, 10);

        LimitUpTitle = $"{name} 涨停分析";
        LimitUpRule = $"{analysis.BoardName} · 单日 {(analysis.IsSt ? "ST " : string.Empty)}±{analysis.LimitPercent:0}%"
            + $" · 下一交易日涨停 {analysis.NextLimitPrice:0.00}"
            + $" · {analysis.AbnormalRule}";

        foreach (var day in analysis.Days)
        {
            LimitUpRows.Add(new LimitUpRow(
                day.Day,
                day.Date.ToString("MM-dd"),
                day.Price.ToString("0.00"),
                LimitUpAnalyzer.Percent(day.DayChangePercent),
                LimitUpAnalyzer.Percent(day.CumulativePercent)));
        }

        var tenth = analysis.Days[^1];
        LimitUpSummary = $"连续 10 个涨停：{tenth.Price:0.00}（累计 {LimitUpAnalyzer.Percent(tenth.CumulativePercent)}）"
            + $" · 触发异动需 3 日累计 {analysis.AbnormalThresholdPercent:0}%（日均约 {analysis.AbnormalDailyPercent:0.0}%）"
            + $" · 严重异常波动需 10 日累计 {analysis.SevereThresholdPercent:0}%";
    }
    // ==================== 持仓截图导入（AI 识别） ====================

    private bool _isImporting;

    private string _importStatus = string.Empty;

    /// <summary>识别出来、待确认的持仓。</summary>
    public ObservableCollection<ImportRow> ImportRows { get; } = new();

    /// <summary>导入状态文案。</summary>
    public string ImportStatus
    {
        get => _importStatus;
        private set => SetProperty(ref _importStatus, value);
    }

    /// <summary>是否正在识别。</summary>
    public bool IsImporting
    {
        get => _isImporting;
        private set
        {
            if (SetProperty(ref _isImporting, value))
            {
                OnPropertyChanged(nameof(HasImportCandidates));
            }
        }
    }

    /// <summary>是否有待确认的识别结果。</summary>
    public bool HasImportCandidates => ImportRows.Count > 0;

    /// <summary>确认导入（把选中的行写入持仓）。</summary>
    public RelayCommand ConfirmImportCommand { get; private set; } = null!;

    /// <summary>取消导入。</summary>
    public RelayCommand CancelImportCommand { get; private set; } = null!;

    /// <summary>把截图交给多模态模型识别，结果放进待确认列表。</summary>
    public async Task ImportFromImageAsync(byte[] image, string mimeType)
    {
        if (IsImporting || image.Length == 0)
        {
            return;
        }

        var provider = _selectedAiProvider ?? _aiSettings.Active;
        if (string.IsNullOrWhiteSpace(provider.ApiKey)
            && !provider.BaseUrl.Contains("127.0.0.1")
            && !provider.BaseUrl.Contains("localhost"))
        {
            ImportStatus = "请先在「设置 → AI 分析」里填写 Key（需要支持图片的多模态模型）";
            return;
        }

        IsImporting = true;
        ImportRows.Clear();
        ImportStatus = $"正在识别（{provider.Model}）…";

        try
        {
            var base64 = Convert.ToBase64String(image);
            var result = await _ai.CompleteVisionAsync(provider, HoldingImportParser.Prompt, base64, mimeType).ConfigureAwait(true);

            if (!result.Ok)
            {
                ImportStatus = "识别失败：" + result.Error;
                return;
            }

            var items = HoldingImportParser.Parse(result.Text);
            if (items.Count == 0)
            {
                ImportStatus = "没有识别到持仓，换个清晰点的截图或换个多模态模型试试";
                return;
            }

            foreach (var item in items)
            {
                var symbol = SymbolParser.TryParse(item.Symbol, out var info, out _)
                    ? info.TencentId
                    : item.Symbol;

                ImportRows.Add(new ImportRow
                {
                    Symbol = symbol,
                    Code = item.Symbol,
                    Name = item.Name,
                    Cost = item.Cost,
                    Shares = item.Shares,
                    IsSelected = true,
                });
            }

            ImportStatus = $"识别到 {items.Count} 条，确认后写入持仓";
            OnPropertyChanged(nameof(HasImportCandidates));
        }
        catch (Exception ex)
        {
            ImportStatus = "识别失败：" + ex.Message;
            AppLog.Error("持仓截图识别失败", ex);
        }
        finally
        {
            IsImporting = false;
        }
    }

    private void ConfirmImport()
    {
        var rows = ImportRows.Where(r => r.IsSelected && r.Cost > 0 && r.Shares > 0).ToList();
        if (rows.Count == 0)
        {
            ImportStatus = "没有勾选任何可导入的行";
            return;
        }

        foreach (var row in rows)
        {
            var existing = _holdings.FirstOrDefault(h =>
                string.Equals(h.Symbol, row.Symbol, StringComparison.OrdinalIgnoreCase));

            if (existing is null)
            {
                _holdings.Add(new HoldingInput { Symbol = row.Symbol, Cost = row.Cost, Shares = row.Shares });
            }
            else
            {
                existing.Cost = row.Cost;
                existing.Shares = row.Shares;
            }
        }

        ImportRows.Clear();
        OnPropertyChanged(nameof(HasImportCandidates));
        ImportStatus = $"已导入 {rows.Count} 条持仓";
        RebuildSymbols();
        _requestSave();
        _ = RefreshAsync();
    }

    private void CancelImport()
    {
        ImportRows.Clear();
        OnPropertyChanged(nameof(HasImportCandidates));
        ImportStatus = string.Empty;
    }

        // ==================== 涨停 / 异动推演 ====================
    // ==================== 自选股 ====================

    private readonly List<WatchItem> _watchItems = new();

    /// <summary>载入自选（启动时由配置恢复）。</summary>
    public void ApplyWatchItems(IEnumerable<WatchItem> items) => LoadWatchItems(items);

    private void LoadWatchItems(IEnumerable<WatchItem> items)
    {
        _watchItems.Clear();
        _watchItems.AddRange(items);

        Watchlist.Clear();
        foreach (var item in _watchItems)
        {
            Watchlist.Add(new WatchRow
            {
                Symbol = item.Symbol,
                Name = item.Name,
                AddedPrice = item.AddedPrice,
                AddedAt = item.AddedAt,
                Price = item.AddedPrice,
            });
        }

        WatchStatus = _watchItems.Count == 0 ? "还没有自选，输入代码后点「加自选」" : $"自选 {_watchItems.Count} 只（不计入成本）";
    }

    /// <summary>导出当前自选，供保存配置。</summary>
    public IReadOnlyList<WatchItem> ExportWatchItems() => _watchItems;

    private async Task AddWatchAsync()
    {
        var text = (EditSymbol ?? string.Empty).Trim();
        if (!SymbolParser.TryParse(text, out var info, out var error))
        {
            WatchStatus = error;
            return;
        }

        if (_watchItems.Any(w => string.Equals(w.Symbol, info.TencentId, StringComparison.OrdinalIgnoreCase)))
        {
            WatchStatus = info.TencentId + " 已在自选里";
            return;
        }

        double price = 0;
        string name = info.Code;
        try
        {
            var batch = await _realtime.FetchAsync(new[] { info }).ConfigureAwait(true);
            if (batch.Quotes.TryGetValue(info.TencentId, out var quote))
            {
                price = quote.Price;
                name = quote.Name;
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("加自选取价失败", ex);
        }

        var item = new WatchItem
        {
            Symbol = info.TencentId,
            Name = name,
            AddedAt = DateTime.Now,
            AddedPrice = price,
        };

        _watchItems.Add(item);
        Watchlist.Add(new WatchRow
        {
            Symbol = item.Symbol,
            Name = item.Name,
            AddedPrice = item.AddedPrice,
            AddedAt = item.AddedAt,
            Price = price,
        });

        RebuildSymbols();
        WatchStatus = $"已加入自选：{name} {info.Code} @ {price:0.00}（不计入成本）";
        _requestSave();
    }

    private void RemoveWatch(object? parameter)
    {
        if (parameter is not WatchRow row)
        {
            return;
        }

        var item = _watchItems.FirstOrDefault(w => string.Equals(w.Symbol, row.Symbol, StringComparison.OrdinalIgnoreCase));
        if (item is not null)
        {
            _watchItems.Remove(item);
        }

        Watchlist.Remove(row);
        RebuildSymbols();
        WatchStatus = $"已移出自选：{row.Name}";
        _requestSave();
    }

    private async Task OpenWatchAsync(object? parameter)
    {
        if (parameter is not WatchRow row)
        {
            return;
        }

        await LoadDetailAsync(row.Symbol).ConfigureAwait(true);
    }

    /// <summary>用实时报价刷新自选价格。</summary>
    private void ApplyWatchQuotes(RealtimeQuoteBatch batch)
    {
        foreach (var row in Watchlist)
        {
            if (batch.Quotes.TryGetValue(row.Symbol, out var quote))
            {
                row.Price = quote.Price;
                if (!string.IsNullOrWhiteSpace(quote.Name))
                {
                    row.Name = quote.Name;
                }
            }
        }
    }
    // ==================== AI 聊天（多轮 + 历史会话） ====================

    private readonly List<AiChatSession> _sessions = new();

    private AiChatSession? _currentSession;

    private ChatHistoryStore? _chatStore;

    private string _chatInput = string.Empty;

    private bool _isChatBusy;

    private ChatBubble? _streamingBubble;

    /// <summary>当前会话的消息气泡。</summary>
    public ObservableCollection<ChatBubble> ChatMessages { get; } = new();

    /// <summary>历史会话列表。</summary>
    public ObservableCollection<ChatSessionItem> ChatSessions { get; } = new();

    /// <summary>当前选中的历史会话。</summary>
    public ChatSessionItem? SelectedChatSession
    {
        get => _selectedChatSession;
        set
        {
            if (SetProperty(ref _selectedChatSession, value) && value?.Session is { } session)
            {
                LoadSession(session);
            }
        }
    }

    private ChatSessionItem? _selectedChatSession;

    /// <summary>输入框内容。</summary>
    public string ChatInput
    {
        get => _chatInput;
        set => SetProperty(ref _chatInput, value);
    }

    /// <summary>是否正在等待回答。</summary>
    public bool IsChatBusy
    {
        get => _isChatBusy;
        private set
        {
            if (SetProperty(ref _isChatBusy, value))
            {
                OnPropertyChanged(nameof(CanSendChat));
            }
        }
    }

    /// <summary>能否发送。</summary>
    public bool CanSendChat => !IsChatBusy;

    /// <summary>发送消息。</summary>
    public AsyncRelayCommand SendChatCommand { get; private set; } = null!;

    /// <summary>新建对话。</summary>
    public RelayCommand NewChatCommand { get; private set; } = null!;

    /// <summary>删除当前对话。</summary>
    public RelayCommand DeleteChatCommand { get; private set; } = null!;

    /// <summary>停止生成。</summary>
    public RelayCommand CancelChatCommand { get; private set; } = null!;

    /// <summary>载入历史会话。</summary>
    public void LoadChatHistory()
    {
        var directory = _settingsDirectory();
        if (string.IsNullOrWhiteSpace(directory))
        {
            return;
        }

        _chatStore = new ChatHistoryStore(directory);
        _sessions.Clear();
        _sessions.AddRange(_chatStore.Load());

        ChatSessions.Clear();
        foreach (var session in _sessions)
        {
            ChatSessions.Add(new ChatSessionItem(session));
        }

        if (_sessions.Count > 0)
        {
            _currentSession = _sessions[0];
            LoadSession(_currentSession);
        }
    }

    private void LoadSession(AiChatSession session)
    {
        _currentSession = session;
        ChatMessages.Clear();
        foreach (var message in session.Messages)
        {
            ChatMessages.Add(new ChatBubble(message.Role == "user", message.Content, message.At));
        }

        _selectedChatSession = ChatSessions.FirstOrDefault(s => s.Session.Id == session.Id);
        OnPropertyChanged(nameof(SelectedChatSession));
    }

    private void StartNewChat()
    {
        var session = new AiChatSession { ProviderId = _aiSettings.ActiveId };
        _currentSession = session;
        ChatMessages.Clear();
        _sessions.Insert(0, session);
        ChatSessions.Insert(0, new ChatSessionItem(session));
        _selectedChatSession = ChatSessions[0];
        OnPropertyChanged(nameof(SelectedChatSession));
    }

    private void DeleteCurrentChat()
    {
        if (_currentSession is null)
        {
            return;
        }

        _sessions.Remove(_currentSession);
        var item = ChatSessions.FirstOrDefault(s => s.Session.Id == _currentSession.Id);
        if (item is not null)
        {
            ChatSessions.Remove(item);
        }

        SaveChatHistory();

        if (_sessions.Count > 0)
        {
            LoadSession(_sessions[0]);
        }
        else
        {
            StartNewChat();
        }
    }

    private void SaveChatHistory()
    {
        _chatStore?.Save(_sessions.Where(s => s.Messages.Count > 0));
    }

    private async Task SendChatAsync()
    {
        var text = (ChatInput ?? string.Empty).Trim();
        if (text.Length == 0 || IsChatBusy)
        {
            return;
        }

        if (_currentSession is null)
        {
            StartNewChat();
        }

        var provider = _selectedAiProvider ?? _aiSettings.Active;
        if (string.IsNullOrWhiteSpace(provider.ApiKey)
            && !provider.BaseUrl.Contains("127.0.0.1")
            && !provider.BaseUrl.Contains("localhost"))
        {
            AiStatus = "请先在「设置 → AI 分析」里填写 Key";
            return;
        }

        var session = _currentSession!;
        session.ProviderId = provider.Id;

        // 首轮把持仓上下文塞进去，后面沿用它
        if (!session.ContextInjected)
        {
            session.Messages.Add(new AiChatMessage
            {
                Role = "user",
                Content = BuildContextMessage(),
                At = DateTime.Now,
            });
            session.ContextInjected = true;
        }

        session.Messages.Add(new AiChatMessage { Role = "user", Content = text, At = DateTime.Now });
        session.RefreshTitle();
        ChatMessages.Add(new ChatBubble(true, text, DateTime.Now));
        ChatInput = string.Empty;

        var reply = new ChatBubble(false, string.Empty, DateTime.Now);
        _streamingBubble = reply;
        ChatMessages.Add(reply);

        IsChatBusy = true;
        using var cts = new CancellationTokenSource();
        _chatCts = cts;
        AiStatus = $"正在回答 · {provider.Name} · {provider.Model} …";

        try
        {
            var messages = new List<AiChatMessage>
            {
                new() { Role = "system", Content = _aiSettings.SystemPrompt },
            };
            messages.AddRange(session.Messages.TakeLast(20));

            var result = await _ai.CompleteChatStreamingAsync(
                provider,
                messages,
                delta => reply.Append(delta),
                cts.Token).ConfigureAwait(true);

            if (result.Ok)
            {
                session.Messages.Add(new AiChatMessage { Role = "assistant", Content = result.Text, At = DateTime.Now });
                session.UpdatedAt = DateTime.Now;
                AiStatus = $"已回答 · {result.LatencyMs / 1000d:0.0}s";
                SaveChatHistory();
            }
            else
            {
                reply.Append("（失败：" + result.Error + "）");
                AiStatus = "回答失败：" + result.Error;
            }
        }
        catch (Exception ex)
        {
            reply.Append("（异常：" + ex.Message + "）");
            AiStatus = "回答失败：" + ex.Message;
            AppLog.Error("AI 对话失败", ex);
        }
        finally
        {
            IsChatBusy = false;
            _streamingBubble = null;
            _chatCts = null;
        }
    }

    private CancellationTokenSource? _chatCts;

    /// <summary>把当前持仓、均线、风险与选中文章整理成上下文。</summary>
    /// <summary>刷新大盘环境（指数 + 板块 + 涨停），供 AI 使用。</summary>
    private async Task RefreshOverviewAsync()
    {
        try
        {
            var indices = await _marketService.FetchIndicesAsync().ConfigureAwait(true);

            if (_limitUp is null)
            {
                _limitUp = await new EastmoneyLimitUpSource().FetchAsync().ConfigureAwait(true);
            }

            if (_snapshot is not null && _turnover.Count == 0)
            {
                var ids = _snapshot.Holdings.Where(h => !h.HasError).Select(h => h.Symbol).ToList();
                _turnover = await _turnoverService.FetchTurnoverAsync(ids).ConfigureAwait(true);
            }
            _overview = new MarketOverview
            {
                Indices = indices,
                TotalAmount = indices
                    .Where(i => i.Code is "000001" or "399106")
                    .Sum(i => i.Amount),
                SectorUp = Sectors.Count(s => s.IsUp),
                SectorDown = Sectors.Count(s => !s.IsUp),
                TopSectors = Sectors.Take(6).Select(s => new SectorQuote(string.Empty, s.Name, s.ChangePercent, 0, 0)).ToList(),
                LimitUp = _limitUp?.Total ?? 0,
                LimitFailed = _limitUp?.FailedTotal ?? 0,
                MaxBoards = _limitUp?.Ladders.FirstOrDefault()?.Stocks.FirstOrDefault()?.Boards ?? 0,
            };
        }
        catch (Exception ex)
        {
            AppLog.Error("大盘环境获取失败", ex);
        }
    }

    private string BuildContextMessage()
    {
        if (_snapshot is null)
        {
            return "（目前没有持仓数据）";
        }

        var ma = new Dictionary<string, IReadOnlyDictionary<int, double?>>(StringComparer.OrdinalIgnoreCase);
        foreach (var holding in _snapshot.Holdings)
        {
            if (SymbolParser.TryParse(holding.Symbol, out var info, out _)
                && _series.TryGetValue(info.TencentId, out var series)
                && series.Bars.Count > 0)
            {
                var map = new Dictionary<int, double?>();
                foreach (var period in new[] { 5, 10, 20, 60 })
                {
                    map[period] = series.Bars.Count >= period ? series.Bars.TakeLast(period).Average(b => b.Close) : null;
                }

                ma[holding.Symbol] = map;
            }
        }

        var context = PortfolioPromptBuilder.Build(_snapshot, ma, _lastRisk, null, "以上是我的当前持仓与行情数据，接下来我会追问，请基于这些数据回答。", _overview, _turnover);
        return context + BuildSelectedNewsBlock();
    }
    /// <summary>AI 分析结果（纯文本）。</summary>
    public string AiResult
    {
        get => _aiResult;
        private set
        {
            if (SetProperty(ref _aiResult, value))
            {
                OnPropertyChanged(nameof(HasAiResult));
            }
        }
    }

    /// <summary>是否有分析结果。</summary>
    public bool HasAiResult => !string.IsNullOrWhiteSpace(_aiResult);

    /// <summary>AI 状态行。</summary>
    public string AiStatus
    {
        get => _aiStatus;
        private set => SetProperty(ref _aiStatus, value);
    }

    /// <summary>是否正在请求。</summary>
    public bool IsAiBusy
    {
        get => _isAiBusy;
        private set
        {
            if (SetProperty(ref _isAiBusy, value))
            {
                OnPropertyChanged(nameof(AiButtonText), nameof(CanAnalyze));
            }
        }
    }

    /// <summary>分析按钮文字。</summary>
    public string AiButtonText => IsAiBusy ? "分析中…" : "AI 分析持仓";

    /// <summary>是否可点分析。</summary>
    public bool CanAnalyze => !IsAiBusy;

    /// <summary>分析当前持仓。</summary>
    public AsyncRelayCommand AnalyzeCommand { get; private set; } = null!;

    /// <summary>取消分析。</summary>
    public RelayCommand CancelAiCommand { get; private set; } = null!;

    /// <summary>由主视图模型注入 AI 配置。</summary>
    public void ApplyAiSettings(AiSettings settings)
    {
        _aiSettings = settings;

        AiProviders.Clear();
        foreach (var provider in settings.Providers)
        {
            AiProviders.Add(provider);
        }

        _selectedAiProvider = settings.Active;
        OnPropertyChanged(nameof(SelectedAiProvider));
        OnPropertyChanged(nameof(AiProviderSummary));
        LoadChatHistory();
    }

    /// <summary>把最近一次风险指标留给 AI 用。</summary>
    public void SetLastRisk(RiskMetrics? metrics) => _lastRisk = metrics;

    /// <summary>把任务指令作为一条消息发到对话里。</summary>
    private async Task RunTaskInChatAsync(AiTaskTemplate? task)
    {
        if (task is null || IsChatBusy)
        {
            return;
        }

        ChatInput = $"请按「{task.Title}」的要求分析我的持仓。{task.Instruction}";
        await SendChatAsync().ConfigureAwait(true);
    }

    private async Task AnalyzeAsync(AiTaskTemplate? task)
    {
        if (IsAiBusy)
        {
            return;
        }

        if (_snapshot is null || _snapshot.Holdings.Count == 0)
        {
            AiStatus = "还没有持仓数据，先刷新一次行情";
            return;
        }

        var provider = _selectedAiProvider ?? _aiSettings.Active;
        if (string.IsNullOrWhiteSpace(provider.ApiKey) && !provider.BaseUrl.Contains("127.0.0.1") && !provider.BaseUrl.Contains("localhost"))
        {
            AiStatus = $"请先在「设置 → AI 分析」里填写 {provider.Name} 的 API Key";
            return;
        }

        _aiCts = new CancellationTokenSource();
        IsAiBusy = true;
        _aiTaskTitle = task?.Title ?? "AI 分析持仓";
        AiStatus = $"正在执行「{_aiTaskTitle}」· {provider.Name} · {provider.Model} …";

        try
        {
            var ma = new Dictionary<string, IReadOnlyDictionary<int, double?>>(StringComparer.OrdinalIgnoreCase);
            foreach (var holding in _snapshot.Holdings)
            {
                if (SymbolParser.TryParse(holding.Symbol, out var info, out _)
                    && _series.TryGetValue(info.TencentId, out var series)
                    && series.Bars.Count > 0)
                {
                    var map = new Dictionary<int, double?>();
                    foreach (var period in new[] { 5, 10, 20, 60 })
                    {
                        map[period] = series.Bars.Count >= period
                            ? series.Bars.TakeLast(period).Average(b => b.Close)
                            : null;
                    }

                    ma[holding.Symbol] = map;
                }
            }

            var prompt = PortfolioPromptBuilder.Build(_snapshot, ma, _lastRisk, null, task?.Instruction) + BuildSelectedNewsBlock();
            var buffer = new System.Text.StringBuilder();
            var result = await _ai.CompleteStreamingAsync(
                provider,
                _aiSettings.SystemPrompt,
                prompt,
                delta =>
                {
                    buffer.Append(delta);
                    AiResult = buffer.ToString();
                    AiStatus = $"{_aiTaskTitle} · 正在接收（{buffer.Length} 字）…";
                },
                _aiCts.Token).ConfigureAwait(true);

            if (result.Ok)
            {
                AiResult = result.Text;
                AiStatus = $"{_aiTaskTitle} · {provider.Name} · {result.LatencyMs / 1000d:0.0}s · {DateTime.Now:HH:mm:ss}";
            }
            else
            {
                AiStatus = "分析失败：" + result.Error;
            }
        }
        catch (Exception ex)
        {
            AiStatus = "分析失败：" + ex.Message;
            AppLog.Error("AI 分析失败", ex);
        }
        finally
        {
            IsAiBusy = false;
            _aiCts?.Dispose();
            _aiCts = null;
        }
    }
    // ==================== 盘口 & 相关文章 ====================

    private readonly EastmoneyNewsSource _newsSource = new();

    private bool _isNewsBusy;

    /// <summary>盘口五档（卖五→买五）。</summary>
    public ObservableCollection<BookRow> OrderBook { get; } = new();

    private string _orderBookStatus = "等待行情";

    /// <summary>盘口状态。</summary>
    public string OrderBookStatus
    {
        get => _orderBookStatus;
        private set => SetProperty(ref _orderBookStatus, value);
    }

    /// <summary>与当前详情标的相关的资讯。</summary>
    public ObservableCollection<NewsRow> NewsList { get; } = new();

    private string _newsStatus = "选中一只标的即可加载相关文章";

    /// <summary>资讯状态。</summary>
    public string NewsStatus
    {
        get => _newsStatus;
        private set => SetProperty(ref _newsStatus, value);
    }

    /// <summary>资讯是否加载中。</summary>
    public bool IsNewsBusy
    {
        get => _isNewsBusy;
        private set => SetProperty(ref _isNewsBusy, value);
    }

    /// <summary>刷新相关文章。</summary>
    public AsyncRelayCommand RefreshNewsCommand { get; private set; } = null!;

    /// <summary>全选 / 取消全选文章。</summary>
    public RelayCommand SelectAllNewsCommand { get; private set; } = null!;

    private bool _allNewsSelected;

    /// <summary>全选状态（按钮文案用）。</summary>
    public string SelectAllNewsText => _allNewsSelected ? "取消全选" : "全选";

    /// <summary>打开文章链接。</summary>
    public RelayCommand OpenNewsCommand { get; private set; } = null!;

    /// <summary>用当前选中标的的报价重建盘口。</summary>
    private void ApplyOrderBook(RealtimeQuote? quote)
    {
        OrderBook.Clear();

        if (quote is null || (quote.Bids.Count == 0 && quote.Asks.Count == 0))
        {
            OrderBookStatus = "无盘口数据（非交易时段或指数无档位）";
            return;
        }

        var maxVolume = quote.Asks.Concat(quote.Bids).Select(b => b.Volume).DefaultIfEmpty(1d).Max();

        for (var i = quote.Asks.Count - 1; i >= 0; i--)
        {
            var level = quote.Asks[i];
            OrderBook.Add(BookRow.From(level, $"卖{i + 1}", true, maxVolume));
        }

        for (var i = 0; i < quote.Bids.Count; i++)
        {
            var level = quote.Bids[i];
            OrderBook.Add(BookRow.From(level, $"买{i + 1}", false, maxVolume));
        }

        OrderBookStatus = $"{quote.Time:HH:mm:ss} · 卖{quote.Asks.Count}档 / 买{quote.Bids.Count}档";
    }

    private async Task LoadNewsAsync(string symbol, string keyword)
    {
        if (IsNewsBusy)
        {
            return;
        }

        IsNewsBusy = true;
        NewsStatus = "正在加载 " + keyword + " 的相关文章…";

        try
        {
            var items = await _newsSource.SearchAsync(keyword, 12).ConfigureAwait(true);
            NewsList.Clear();
            foreach (var item in items)
            {
                NewsList.Add(new NewsRow { Item = item });
            }

            NewsStatus = items.Count == 0
                ? "没有找到相关文章（可换个关键词或稍后再试）"
                : $"{keyword} · 最近 {items.Count} 条 · 勾选后会作为 AI 分析参考";
        }
        catch (Exception ex)
        {
            NewsStatus = "加载失败：" + ex.Message;
            AppLog.Error("加载资讯失败", ex);
        }
        finally
        {
            IsNewsBusy = false;
        }
    }

    private void ToggleSelectAllNews()
    {
        _allNewsSelected = !_allNewsSelected;
        foreach (var row in NewsList)
        {
            row.IsSelected = _allNewsSelected;
        }

        OnPropertyChanged(nameof(SelectAllNewsText));
    }

    private void OpenNews(object? parameter)
    {
        var row = parameter as NewsRow ?? NewsList.FirstOrDefault();
        if (row is null || string.IsNullOrWhiteSpace(row.Item.Url))
        {
            return;
        }

        try
        {
            if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(row.Item.Url)
                {
                    UseShellExecute = true,
                });
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("打开文章失败", ex);
        }
    }

    /// <summary>详情标的切换后补拉盘口与相关文章（失败不影响 K 线）。</summary>
    /// <summary>查当前标的所属板块（东财 f127），并匹配板块涨幅。</summary>
    private async Task RefreshStockSectorAsync(SymbolInfo info)
    {
        try
        {
            var market = info.TencentId.StartsWith("sh", StringComparison.OrdinalIgnoreCase) ? "1" : "0";
            var url = $"https://push2.eastmoney.com/api/qt/stock/get?secid={market}.{info.Code}&fields=f127,f128,f140";
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 StockLab/1.0");
            client.DefaultRequestHeaders.TryAddWithoutValidation("Referer", "https://quote.eastmoney.com/");

            var body = await client.GetStringAsync(url).ConfigureAwait(true);
            var node = System.Text.Json.Nodes.JsonNode.Parse(body);
            var industry = node?["data"]?["f127"]?.GetValue<string>();
            var leader = node?["data"]?["f128"]?.GetValue<string>();

            if (string.IsNullOrWhiteSpace(industry))
            {
                StockSectorText = string.Empty;
                return;
            }

            var matched = _sectorAll.FirstOrDefault(s => industry.Contains(s.Name) || s.Name.Contains(industry));
            var suffix = matched is not null ? $" · 板块 {matched.ChangeText}" : string.Empty;
            var leaderText = string.IsNullOrWhiteSpace(leader) ? string.Empty : $" · 领涨 {leader}";
            StockSectorText = $"{info.Code} 所属：{industry}{suffix}{leaderText}";
        }
        catch (Exception)
        {
            StockSectorText = string.Empty;
        }
    }
    private async Task RefreshDetailExtrasAsync(SymbolInfo info)
    {
        try
        {
            var batch = await _realtime.FetchAsync(new[] { info }).ConfigureAwait(true);
            if (batch.Quotes.TryGetValue(info.TencentId, out var quote))
            {
                _lastDetailQuote = quote;
                ApplyOrderBook(quote);
                ApplyTodayBarFromQuote();
                ApplyOrderBookStats(quote);
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("加载盘口失败", ex);
            OrderBookStatus = "盘口加载失败";
        }

        await RefreshNewsAsync().ConfigureAwait(true);
        await RefreshStockSectorAsync(info).ConfigureAwait(true);
    }
    // ==================== 今日热门板块 ====================

    private readonly EastmoneySectorSource _sectorSource = new();

    private readonly MarketOverviewService _marketService = new();

    private readonly MarketOverviewService _turnoverService = new();

    private MarketOverview? _overview;

    private LimitUpSnapshot? _limitUp;

    private IReadOnlyDictionary<string, TurnoverInfo> _turnover =
        new Dictionary<string, TurnoverInfo>(StringComparer.OrdinalIgnoreCase);

    private string _sectorStatus = "正在加载板块行情…";

    private bool _isSectorBusy;

    /// <summary>自选股（不计入成本，单独跟踪）。</summary>
    public ObservableCollection<WatchRow> Watchlist { get; } = new();

    /// <summary>自选提示（加入/删除反馈）。</summary>
    private string _watchStatus = string.Empty;

    public string WatchStatus
    {
        get => _watchStatus;
        private set => SetProperty(ref _watchStatus, value);
    }

    /// <summary>把左侧输入框的代码加入自选。</summary>
    public AsyncRelayCommand AddWatchCommand { get; private set; } = null!;

    /// <summary>移除自选。</summary>
    public RelayCommand RemoveWatchCommand { get; private set; } = null!;

    /// <summary>看自选的详情（K 线 + 盘口 + 文章 + 板块）。</summary>
    public AsyncRelayCommand OpenWatchCommand { get; private set; } = null!;

    /// <summary>热门板块（涨幅榜 + 跌幅榜）。</summary>
    public ObservableCollection<SectorRow> Sectors { get; } = new();
    private string _sectorSortMode = "up";

    public string SectorSortMode
    {
        get => _sectorSortMode;
        set
        {
            if (SetProperty(ref _sectorSortMode, value))
            {
                SortSectors();
            }
        }
    }

    /// <summary>Top 3 sectors for the headline row.</summary>
    public ObservableCollection<SectorRow> TopSectors { get; } = new();

    private string _stockSectorText = string.Empty;

    public string StockSectorText
    {
        get => _stockSectorText;
        private set => SetProperty(ref _stockSectorText, value);
    }

    private readonly List<SectorQuote> _sectorAll = new();

    private void SortSectors()
    {
        var snapshot = _sectorAll.ToList();
        List<SectorQuote> sorted;
        if (_sectorSortMode == "down")
        {
            sorted = snapshot.OrderBy(s => s.ChangePercent).ToList();
        }
        else if (_sectorSortMode == "amount")
        {
            sorted = snapshot.OrderByDescending(s => s.Amount).ToList();
        }
        else
        {
            sorted = snapshot.OrderByDescending(s => s.ChangePercent).ToList();
        }

        var max = snapshot.Count == 0 ? 1d : snapshot.Max(s => Math.Abs(s.ChangePercent));

        Sectors.Clear();
        TopSectors.Clear();
        for (var i = 0; i < sorted.Count; i++)
        {
            var row = SectorRow.From(sorted[i], max);
            Sectors.Add(row);
            if (i < 3)
            {
                TopSectors.Add(row);
            }
        }
    }
    /// <summary>涨停梯队（高板在前）。</summary>
    public ObservableCollection<LadderRow> Ladders { get; } = new();

    /// <summary>涨停概况文本。</summary>
    public string LadderStatus => _limitUp is null || _limitUp.Total == 0
        ? "暂无涨停数据"
        : $"{_limitUp.Date} · 涨停 {_limitUp.Total} 家 / 炸板 {_limitUp.FailedTotal} 家";

    /// <summary>板块状态。</summary>
    public string SectorStatus
    {
        get => _sectorStatus;
        private set => SetProperty(ref _sectorStatus, value);
    }

    /// <summary>刷新板块。</summary>
    public AsyncRelayCommand RefreshSectorsCommand { get; private set; } = null!;

    /// <summary>切换板块排序（up / down / amount）。</summary>
    public RelayCommand SetSectorSortCommand { get; private set; } = null!;

    /// <summary>把上次成功的板块行情落到配置目录，接口限流时兜底。</summary>
    private void SaveSectorCache(IReadOnlyList<SectorQuote> list)
    {
        try
        {
            var directory = _settingsDirectory();
            if (string.IsNullOrWhiteSpace(directory))
            {
                return;
            }

            Directory.CreateDirectory(directory);
            var json = System.Text.Json.JsonSerializer.Serialize(list);
            File.WriteAllText(Path.Combine(directory, "sector-cache.json"), json);
        }
        catch (Exception)
        {
            // 缓存失败不影响主流程
        }
    }

    private List<SectorQuote> LoadSectorCache()
    {
        try
        {
            var directory = _settingsDirectory();
            if (string.IsNullOrWhiteSpace(directory))
            {
                return new List<SectorQuote>();
            }

            var file = Path.Combine(directory, "sector-cache.json");
            if (!File.Exists(file))
            {
                return new List<SectorQuote>();
            }

            return System.Text.Json.JsonSerializer.Deserialize<List<SectorQuote>>(File.ReadAllText(file))
                ?? new List<SectorQuote>();
        }
        catch (Exception)
        {
            return new List<SectorQuote>();
        }
    }
    private async Task RefreshSectorsAsync()
    {
        if (_isSectorBusy)
        {
            return;
        }

        _isSectorBusy = true;
        SectorStatus = "正在加载板块行情…";

        try
        {
            var list = await _sectorSource.FetchAsync(9).ConfigureAwait(true);
            Sectors.Clear();

            if (list.Count == 0)
            {
                var cached = LoadSectorCache();
                if (cached.Count > 0)
                {
                    Sectors.Clear();
                    var maxCached = cached.Max(s => Math.Abs(s.ChangePercent));
                    foreach (var item in cached.OrderByDescending(s => s.ChangePercent))
                    {
                        Sectors.Add(SectorRow.From(item, maxCached));
                    }

                    SectorStatus = $"{DateTime.Now:HH:mm:ss} · 接口限流，显示上次缓存 · {(EastmoneySectorSource.LastError ?? "无响应")}";
                }
                else
                {
                    SectorStatus = "板块获取失败：" + (EastmoneySectorSource.LastError ?? "接口未返回数据");
                }
                return;
                return;
            }

            var max = list.Max(s => Math.Abs(s.ChangePercent));
            foreach (var item in list.OrderByDescending(s => s.ChangePercent))
            {
                Sectors.Add(SectorRow.From(item, max));
            }

            SaveSectorCache(list);
            var up = list.Count(s => s.IsUp);
            SectorStatus = $"{DateTime.Now:HH:mm:ss} · 涨 {up} / 跌 {list.Count - up} · 行业板块";
        }
        catch (Exception ex)
        {
            SectorStatus = "板块加载失败：" + ex.Message;
            AppLog.Error("加载板块失败", ex);
        }
        finally
        {
            _isSectorBusy = false;
        }
    }
    /// <summary>盘口明细文本（委比 / 外内盘 / 量比 / 换手 / 振幅）。</summary>
    public ObservableCollection<BookStat> BookStats { get; } = new();

    /// <summary>用最新报价刷新盘口明细。</summary>
    private void ApplyOrderBookStats(RealtimeQuote? quote)
    {
        BookStats.Clear();
        if (quote is null)
        {
            return;
        }

        var bidVolume = quote.Bids.Sum(b => b.Volume);
        var askVolume = quote.Asks.Sum(a => a.Volume);
        var total = bidVolume + askVolume;
        var weiBi = total > 1e-9 ? (bidVolume - askVolume) / total * 100d : 0d;

        BookStats.Add(new BookStat("委比", weiBi.ToString("+0.0;-0.0;0.0") + "%", weiBi >= 0));
        BookStats.Add(new BookStat("外盘", Common.Format.AmountShort(quote.OuterVolume) + "手", true));
        BookStats.Add(new BookStat("内盘", Common.Format.AmountShort(quote.InnerVolume) + "手", false));
        BookStats.Add(new BookStat("量比", quote.VolumeRatio.ToString("0.00"), quote.VolumeRatio >= 1));
        BookStats.Add(new BookStat("换手", quote.TurnoverRate.ToString("0.00") + "%", quote.TurnoverRate >= 3));
        BookStats.Add(new BookStat("振幅", quote.Amplitude.ToString("0.00") + "%", quote.Amplitude >= 5));
        BookStats.Add(new BookStat("涨停", quote.LimitUp > 0 ? quote.LimitUp.ToString("0.00") : "--", true));
        BookStats.Add(new BookStat("跌停", quote.LimitDown > 0 ? quote.LimitDown.ToString("0.00") : "--", false));
    }
    /// <summary>刷新当前详情标的的相关文章。</summary>
    private async Task RefreshNewsAsync()
    {
        if (string.IsNullOrEmpty(_detailSymbol))
        {
            return;
        }

        var title = DetailTitle;
        var space = title.IndexOf(' ');
        var keyword = space > 0 ? title[..space] : title;
        if (string.IsNullOrWhiteSpace(keyword))
        {
            keyword = _detailSymbol;
        }

        await LoadNewsAsync(_detailSymbol, keyword).ConfigureAwait(true);
    }
    /// <summary>AI 分析时可附带的文章摘要。</summary>
    private string BuildSelectedNewsBlock()
    {
        var selected = NewsList.Where(n => n.IsSelected).Take(8).ToList();
        if (selected.Count == 0)
        {
            return string.Empty;
        }

        var builder = new System.Text.StringBuilder();
        builder.AppendLine();
        builder.AppendLine("【用户选中的参考文章（只作背景，不要当成事实断言）】");
        foreach (var row in selected)
        {
            builder.AppendLine($"- {row.Item.Time:yyyy-MM-dd} {row.Item.Media}：{row.Item.Title}｜{row.Item.Summary}");
        }

        return builder.ToString();
    }
    /// <summary>设置实时行情源优先级（id 列表，靠前的先用）。</summary>
    public void SetRealtimePriority(IReadOnlyList<string> ids) => _realtime.SetPriority(ids);

    /// <summary>开始 / 停止监测。</summary>
    private void ToggleMonitor()
    {
        if (IsMonitoring)
        {
            StopMonitor();
        }
        else
        {
            StartMonitor();
        }
    }

    /// <summary>
    ///     轮询节拍：1 秒档实际按 600ms 触发（单轮抓取约 250~450ms，取完后立刻再拉），
    ///     兼顾「尽量快」与「不把公开行情接口打到限流」。
    /// </summary>
    private static TimeSpan TickInterval(int seconds) =>
        TimeSpan.FromMilliseconds(seconds <= 1 ? 600 : seconds * 1000d);

    /// <summary>开始日间监测：先确保已有日线，再按间隔轮询实时价。</summary>
    public void StartMonitor()
    {
        if (_holdings.Count == 0)
        {
            StatusText = "还没有持仓，无法开始监测";
            StatusBrush = Palette.Warn;
            return;
        }

        if (_series.Count == 0)
        {
            _ = StartMonitorAfterRefreshAsync();
            return;
        }

        BeginTimer();
    }

    private async Task StartMonitorAfterRefreshAsync()
    {
        await RefreshAsync().ConfigureAwait(true);
        BeginTimer();
    }

    private void BeginTimer()
    {
        RebuildSymbols();
        if (_symbols.Count == 0)
        {
            StatusText = "持仓代码无法解析，无法监测";
            StatusBrush = Palette.Warn;
            return;
        }

        IsMonitoring = true;
        SessionText = TradingSession.Describe(DateTime.Now);
        QuoteStatusText = "正在获取实时价…";
        _monitorTimer.Interval = TickInterval(_intervalSeconds);
        _monitorTimer.Start();
        _ = RefreshQuoteAsync();
    }

    /// <summary>停止监测并回到收盘价口径。</summary>
    public void StopMonitor()
    {
        _monitorTimer.Stop();
        IsMonitoring = false;
        QuoteStatusText = "已停止监测（显示收盘价）";
        _ = RefreshAsync();
    }

    /// <summary>
    ///     启动时自动同步：
    ///     1）先拉一次实时价，更新持仓统计与最新价位（休市时也刷新一次，拿到最新收盘价）；
    ///     2）若当前处于 A 股交易时段，自动开启日间监测，并把频率提到最快（1 秒）；
    ///     3）非交易时段则只在「上次退出时正在监测」的情况下恢复。
    /// </summary>
    public async Task AutoStartAsync()
    {
        if (_holdings.Count == 0)
        {
            SessionText = TradingSession.Describe(DateTime.Now);
            return;
        }

        if (_series.Count == 0)
        {
            await RefreshAsync().ConfigureAwait(true);
        }

        // 打开即拉一次最新价：市值、盈亏、今日与本月统计立刻是最新的
        await RefreshQuoteAsync().ConfigureAwait(true);

        var now = DateTime.Now;
        SessionText = TradingSession.Describe(now);
        var trading = TradingSession.IsTradingTime(now);

        if (!trading && !_autoMonitor)
        {
            StatusText = "已按最新价更新持仓统计";
            StatusBrush = Palette.Secondary;
            return;
        }

        _autoMonitor = false;

        // 交易时段：越快越好，直接压到 1 秒
        if (trading && _intervalSeconds > 1)
        {
            IntervalSeconds = 1;
        }

        BeginTimer();

        StatusText = trading ? "交易时段：已自动开启实时监测（1 秒刷新）" : "已恢复上次的实时监测";
        StatusBrush = trading ? Palette.Accent : Palette.Secondary;
    }

    /// <summary>兼容旧调用：启动时自动同步（异步执行，不阻塞首屏）。</summary>
    public void StartMonitorIfConfigured() => _ = AutoStartAsync();

    /// <summary>拉一次实时价并在本地重算持仓指标。</summary>
    public async Task RefreshQuoteAsync()
    {
        if (IsQuoteBusy)
        {
            return;
        }

        if (_symbols.Count == 0)
        {
            RebuildSymbols();
        }

        if (_symbols.Count == 0)
        {
            return;
        }

        IsQuoteBusy = true;
        try
        {
            // 盯盘优先：1~2 秒档强制拉最新，其余档允许 900ms 缓存
            var maxAge = TimeSpan.FromMilliseconds(_intervalSeconds <= 2 ? 0 : 900);
            var batch = await _realtime.FetchAsync(_symbols, maxAge).ConfigureAwait(true);
            SessionText = TradingSession.Describe(DateTime.Now);

            if (!batch.HasQuotes)
            {
                QuoteStatusText = $"行情获取失败：{batch.Message ?? "无数据"}";
                return;
            }

            ApplyQuotes(batch);
            QuoteStatusText = batch.Message is null
                ? $"{batch.SourceName} · {batch.FetchedAt:HH:mm:ss}"
                : $"{batch.SourceName} · {batch.FetchedAt:HH:mm:ss} · {batch.Message}";
        }
        catch (Exception ex)
        {
            AppLog.Error("实时行情刷新失败", ex);
            QuoteStatusText = "行情刷新失败：" + ex.Message;
        }
        finally
        {
            IsQuoteBusy = false;
        }
    }

    private void ApplyQuotes(RealtimeQuoteBatch batch)
    {
        if (_series.Count == 0)
        {
            return;
        }

        var options = BuildOptions();
        var metrics = new List<HoldingMetrics>(_holdings.Count);
        var liveCount = 0;

        foreach (var input in _holdings)
        {
            if (!SymbolParser.TryParse(input.Symbol, out var info, out _))
            {
                continue;
            }

            if (!_series.TryGetValue(info.TencentId, out var series))
            {
                metrics.Add(HoldingMetrics.Failed(input, "缺少日线数据"));
                continue;
            }

            batch.Quotes.TryGetValue(info.TencentId, out var quote);
            if (quote is { IsValid: true })
            {
                liveCount++;
            }

            metrics.Add(PortfolioService.Recalculate(input, series, options, quote));
        }

        var snapshot = PortfolioSnapshot.Create(
            metrics,
            options,
            _snapshot?.SourceName ?? string.Empty,
            false,
            Array.Empty<string>());

        _snapshot = snapshot;
        Render(snapshot);

        SourceText = _realtime.LastSourceName is { Length: > 0 } name ? $"实时 · {name}" : "实时";
        LastUpdatedText = $"{liveCount}/{_holdings.Count} 只实时 · {DateTime.Now:HH:mm:ss}";
    }

    /// <summary>按当前持仓重建需要监测的代码列表。</summary>
    private void RebuildSymbols()
    {
        var list = new List<SymbolInfo>();
        foreach (var input in _holdings)
        {
            if (SymbolParser.TryParse(input.Symbol, out var info, out _))
            {
                list.Add(info);
            }
        }

        _symbols = list;
    }

    // ==================== 持仓详情：K 线 + 均线 + 成交量 + 资金 ====================

    /// <summary>可选的详情区间。</summary>
    public ObservableCollection<RangeOption> RangeOptions { get; } = new();

    /// <summary>可勾选的均线周期。</summary>
    public ObservableCollection<MaOption> MaOptions { get; } = new();

    /// <summary>主力资金指标（今日 / 5 日 / 20 日 / 净占比）。</summary>
    public ObservableCollection<StatItem> FlowStats { get; } = new();

    /// <summary>返回当前详情区间（交易日数）。</summary>
    public int DetailRangeDays => RangeOptions.FirstOrDefault(x => x.IsActive)?.Days ?? 120;

    /// <summary>详情标题（名称 + 代码）。</summary>
    public string DetailTitle
    {
        get => _detailTitle;
        private set => SetProperty(ref _detailTitle, value);
    }

    /// <summary>详情副标题（区间与均线说明）。</summary>
    public string DetailSubtitle
    {
        get => _detailSubtitle;
        private set => SetProperty(ref _detailSubtitle, value);
    }

    /// <summary>详情状态（取数 / 资金流向失败提示）。</summary>
    public string DetailStatusText
    {
        get => _detailStatusText;
        private set => SetProperty(ref _detailStatusText, value);
    }

    /// <summary>K 线图模型。</summary>
    public ChartModel? DetailChart
    {
        get => _detailChart;
        private set => SetProperty(ref _detailChart, value);
    }

    /// <summary>成交量柱。</summary>
    public VolumeBarSet? DetailVolume
    {
        get => _detailVolume;
        private set => SetProperty(ref _detailVolume, value);
    }

    /// <summary>重新渲染当前详情。</summary>
    public RelayCommand RefreshDetailCommand { get; }

    /// <summary>切换详情区间。</summary>
    public RelayCommand SetRangeCommand { get; }

    /// <summary>勾选 / 取消均线。</summary>
    public RelayCommand ToggleMaCommand { get; }

    private string _detailTitle = "持仓详情";

    private string _detailSubtitle = "点击表格中任意一行，查看该标的的区间 K 线、成交量与主力资金";

    private string _detailStatusText = string.Empty;

    private ChartModel? _detailChart;

    private VolumeBarSet? _detailVolume;

    private string _detailSymbol = string.Empty;

    private BarSeries? _detailSeries;

    private RealtimeQuote? _lastDetailQuote;

    private readonly MoneyFlowService _moneyFlow = new();

    private void BuildDetailOptions()
    {
        RangeOptions.Add(new RangeOption { Label = "近1月", Days = 20, IsActive = false });
        RangeOptions.Add(new RangeOption { Label = "近3月", Days = 60, IsActive = false });
        RangeOptions.Add(new RangeOption { Label = "近6月", Days = 120, IsActive = true });
        RangeOptions.Add(new RangeOption { Label = "近1年", Days = 250, IsActive = false });
        RangeOptions.Add(new RangeOption { Label = "全部", Days = 0, IsActive = false });

        MaOptions.Add(new MaOption { Period = 5, IsOn = true });
        MaOptions.Add(new MaOption { Period = 10, IsOn = true });
        MaOptions.Add(new MaOption { Period = 20, IsOn = true });
        MaOptions.Add(new MaOption { Period = 60, IsOn = false });
    }

    /// <summary>点持仓行时载入详情（优先用已缓存的日线，不再联网）。</summary>
    public async Task LoadDetailAsync(string symbol)
    {
        if (!SymbolParser.TryParse(symbol, out var info, out _))
        {
            return;
        }

        _detailSymbol = info.TencentId;
        _ = RefreshDetailExtrasAsync(info);
        var holding = _holdings.FirstOrDefault(h =>
            string.Equals(h.Symbol, info.TencentId, StringComparison.OrdinalIgnoreCase));

        DetailTitle = $"{(!string.IsNullOrWhiteSpace(holding?.Name) ? holding!.Name : info.Code)}  {info.Code}";
        DetailStatusText = "正在加载 K 线…";

        if (!_series.TryGetValue(info.TencentId, out var series))
        {
            series = await _service.LoadSeriesAsync(info).ConfigureAwait(true);
            if (series is null)
            {
                DetailStatusText = "K 线取数失败，请稍后重试";
                DetailChart = new ChartModel { EmptyText = "K 线取数失败" };
                DetailVolume = null;
                return;
            }

            _series[info.TencentId] = series;
        }

        _detailSeries = series;
        RenderDetail(series);
        _ = LoadMoneyFlowAsync(info);
    }

    /// <summary>
    /// 日线数据常常缺当天（收盘后才有），用实时报价补一根当日 K 线，
    /// 这样当天也有量柱，且能一天一天往前后翻。
    /// </summary>
    /// <summary>
    /// 日线数据常常缺当天（收盘后才有），用实时报价补一根当日 K 线，
    /// 这样当天也有量柱，且能一天一天往前后翻。
    /// </summary>
    /// <summary>拿到最新报价后，把当日那根 K 线补上并重绘（幂等）。</summary>
    private void ApplyTodayBarFromQuote()
    {
        if (_detailSeries is null || _lastDetailQuote is null)
        {
            return;
        }
        if (_lastDetailQuote.PrevClose > 0 && _detailSeries is not null)
        {
            UpdateLimitUpAnalysis(_detailSeries.Symbol, _detailSeries.Name, _lastDetailQuote.PrevClose);
        }


        var next = BarMerger.AppendQuoteBarIfMissing(_detailSeries, _lastDetailQuote);
        if (next.Bars.Count == _detailSeries.Bars.Count)
        {
            return;
        }

        _detailSeries = next;
        RenderDetail(next);
    }
    /// <summary>日线缺当日时用实时报价补一根（幂等）。</summary>
    public static BarSeries AppendTodayBarIfMissing(BarSeries series, RealtimeQuote? quote) =>
        BarMerger.AppendQuoteBarIfMissing(series, quote);
    private void RenderDetail(BarSeries series)
    {
        if (_lastDetailQuote is { PrevClose: > 0 } limitQuote
            && string.Equals(limitQuote.Symbol, series.Symbol, StringComparison.OrdinalIgnoreCase))
        {
            UpdateLimitUpAnalysis(series.Symbol, series.Name, limitQuote.PrevClose);
        }

        // 渲染入口统一补齐当日 K 线：无论行情先到还是日线先到，图里都要有今天
        if (_lastDetailQuote is { } todayQuote
            && string.Equals(todayQuote.Symbol, series.Symbol, StringComparison.OrdinalIgnoreCase))
        {
            series = BarMerger.AppendQuoteBarIfMissing(series, todayQuote);
            _detailSeries = series;
        }


        var bars = series.Bars;
        var days = DetailRangeDays;
        IReadOnlyList<Bar> slice = days > 0 && bars.Count > days
            ? bars.Skip(bars.Count - days).ToList()
            : bars;

        var periods = MaOptions.Where(x => x.IsOn).Select(x => x.Period).ToList();

        DetailChart = ChartBuilder.BuildKLine(slice, periods, "暂无 K 线数据");
        DetailVolume = ChartBuilder.BuildVolume(slice);

        var rangeLabel = RangeOptions.FirstOrDefault(x => x.IsActive)?.Label ?? "近6月";
        var maLabel = periods.Count > 0 ? string.Join(" / ", periods.Select(p => $"MA{p}")) : "未选均线";
        DetailSubtitle = $"{rangeLabel} · {slice.Count} 个交易日 · {maLabel}";
        DetailStatusText = string.Empty;

    }

    private async Task LoadMoneyFlowAsync(SymbolInfo info)
    {
        var series = await _moneyFlow.GetAsync(info, 120).ConfigureAwait(true);

        FlowStats.Clear();

        if (series is null || !series.HasData)
        {
            DetailStatusText = "主力资金数据暂不可用（只有 A 股个股有资金流向）";
            FlowStats.Add(new StatItem { Label = "主力资金", Value = "—", Sub = "暂无数据", AccentBrush = Palette.Muted });
            return;
        }

        var latest = series.Latest!;
        var sum5 = series.SumMain(5);
        var sum20 = series.SumMain(20);

        FlowStats.Add(new StatItem
        {
            Label = "今日主力净流入",
            Value = SignedMoney(latest.MainNet),
            Sub = $"净占比 {Format.PercentPlain(latest.MainPct / 100d, 2)}",
            ValueBrush = Palette.Tone(latest.MainNet),
            AccentBrush = Palette.Tone(latest.MainNet),
        });
        FlowStats.Add(new StatItem
        {
            Label = "5 日主力净流入",
            Value = SignedMoney(sum5),
            Sub = "连续 5 个交易日累计",
            ValueBrush = Palette.Tone(sum5),
            AccentBrush = Palette.Tone(sum5),
        });
        FlowStats.Add(new StatItem
        {
            Label = "20 日主力净流入",
            Value = SignedMoney(sum20),
            Sub = "近 20 个交易日累计",
            ValueBrush = Palette.Tone(sum20),
            AccentBrush = Palette.Tone(sum20),
        });
        FlowStats.Add(new StatItem
        {
            Label = "超大单今日",
            Value = SignedMoney(latest.SuperNet),
            Sub = $"大单 {SignedMoney(latest.LargeNet)}",
            ValueBrush = Palette.Tone(latest.SuperNet),
            AccentBrush = Palette.Violet,
        });

        DetailStatusText = $"资金流向：东方财富 · {latest.Date:MM-dd}";
    }

    /// <summary>切换详情区间：立即用已缓存的日线重绘（缓存缺失时自动补取）。</summary>
    private void SetDetailRange(RangeOption option)
    {
        foreach (var item in RangeOptions)
        {
            item.IsActive = ReferenceEquals(item, option);
        }

        RefreshDetailChart();
    }

    /// <summary>勾选 / 取消均线（IsChecked 已由双向绑定写入，这里只负责重绘）。</summary>
    private void ToggleDetailMa(MaOption option)
    {
        RefreshDetailChart();
    }

    /// <summary>用当前区间与均线设置重绘详情；没有日线时按需加载。</summary>
    public void RefreshDetailChart()
    {
        if (_detailSeries is not null)
        {
            RenderDetail(_detailSeries);
            DetailStatusText = $"已更新 {DateTime.Now:HH:mm:ss}";
            return;
        }

        if (!string.IsNullOrEmpty(_detailSymbol))
        {
            _ = LoadDetailAsync(_detailSymbol);
        }
    }

    // ==================== 编辑 ====================

    private async Task SaveHoldingAsync()
    {
        if (!SymbolParser.TryParse(EditSymbol, out var info, out var error))
        {
            StatusText = error;
            StatusBrush = Palette.Up;
            return;
        }

        var cost = (double)(EditCost ?? 0m);
        var shares = (double)(EditShares ?? 0m);

        if (cost <= 0 || shares <= 0)
        {
            StatusText = "成本价与数量都必须大于 0";
            StatusBrush = Palette.Up;
            return;
        }

        var existing = _holdings.FirstOrDefault(h =>
            string.Equals(h.Symbol, info.TencentId, StringComparison.OrdinalIgnoreCase));

        if (existing is null)
        {
            _holdings.Add(new HoldingInput { Symbol = info.TencentId, Cost = cost, Shares = shares });
            StatusText = $"已添加 {info.Code}";
        }
        else
        {
            existing.Cost = cost;
            existing.Shares = shares;
            StatusText = $"已更新 {info.Code}";
        }

        StatusBrush = Palette.Accent;
        UpdateEditHint();
        HoldingsChanged?.Invoke(this, EventArgs.Empty);
        _requestSave();
        await RefreshAsync().ConfigureAwait(true);
    }

    private void RemoveHolding()
    {
        if (!SymbolParser.TryParse(EditSymbol, out var info, out _))
        {
            StatusText = "请先在左侧填入要删除的代码";
            StatusBrush = Palette.Warn;
            return;
        }

        var existing = _holdings.FirstOrDefault(h =>
            string.Equals(h.Symbol, info.TencentId, StringComparison.OrdinalIgnoreCase));

        if (existing is null)
        {
            StatusText = $"{info.Code} 不在持仓中";
            StatusBrush = Palette.Warn;
            return;
        }

        _holdings.Remove(existing);
        EditSymbol = string.Empty;
        StatusText = $"已删除 {info.Code}";
        StatusBrush = Palette.Secondary;
        UpdateEditHint();
        HoldingsChanged?.Invoke(this, EventArgs.Empty);
        _requestSave();
        _ = RefreshAsync();
    }

    /// <summary>点击表格行时把该标的载入编辑区。</summary>
    public void LoadForEdit(HoldingRow row)
    {
        EditSymbol = row.Symbol;
        EditCost = (decimal)row.Cost;
        EditShares = (decimal)row.Shares;

        foreach (var item in Rows)
        {
            item.IsSelected = ReferenceEquals(item, row);
            item.RowBrush = ReferenceEquals(item, row) ? Palette.AccentSoft : Brushes.Transparent;
        }

        _ = LoadDetailAsync(row.Symbol);
    }

    private void UpdateEditHint()
    {
        if (_holdings.Count > 0)
        {
            return;
        }

        StatusText = "还没有持仓。填写代码、成本、数量后点「保存持仓」。";
        StatusBrush = Palette.Secondary;
    }

    private void RefreshPlaceholders()
    {
        Stats.Clear();
        Stats.Add(new StatItem { Label = "总市值", Value = "—", Sub = "等待行情", AccentBrush = Palette.Accent });
        Stats.Add(new StatItem { Label = "总成本", Value = "—", Sub = "按录入成本价计算", AccentBrush = Palette.Muted });
        Stats.Add(new StatItem { Label = "总盈亏", Value = "—", Sub = "含浮动盈亏", AccentBrush = Palette.Accent });
        Stats.Add(new StatItem { Label = "今日盈亏", Value = "—", Sub = "较上一交易日", AccentBrush = Palette.Warn });
        Stats.Add(new StatItem { Label = "本月盈亏", Value = "—", Sub = "较上月最后收盘", AccentBrush = Palette.Violet });
        Stats.Add(new StatItem { Label = "涨跌分布", Value = "—", Sub = "按当日涨跌统计", AccentBrush = Palette.Accent });
    }
}
