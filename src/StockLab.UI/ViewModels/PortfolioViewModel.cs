// //*********************************************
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

    /// <summary>上一次刷新时的报价指纹：没变化就跳过整轮重算，避免每 2 秒一次全量重排。</summary>
    private string _lastQuoteSignature = string.Empty;

    /// <summary>净值曲线 / 提醒求值这类重活的最小间隔：盯盘每 2 秒重算一次会让滚动明显掉帧。</summary>
    private DateTime _lastHeavyRefreshAt = DateTime.MinValue;

    // 用户正在滑动列表：此时先不刷新界面，避免行情刷新打断滚动
    private bool _uiFrozenForScroll;

    private bool _uiRefreshPending;

    // 缓存统计要查 SQLite，每 2 秒查一次会在滚动时抢 UI 线程，改为 60 秒一次
    private DateTime _lastCacheStatsAt = DateTime.MinValue;

    private DateTime _lastAlertCheckAt = DateTime.MinValue;

    private bool _isQuoteBusy;

    // Android 上 1 秒刷新频率太高，滚动会明显掉帧，默认 2 秒
    private int _intervalSeconds = OperatingSystem.IsAndroid() ? 2 : 1;

    private string _quoteStatusText = "未开始监测";

    private string _sessionText = string.Empty;

    private string _editSymbol = string.Empty;

    private decimal? _editCost = 10m;

    private decimal? _editShares = 1000m;

    private string _dealSummaryText = "还没有成交记录";

    private List<TradeEntry> _trades = new();

    private BarCache? _barCache;

    private string? _barCacheDir;

    private IReadOnlyList<NavPoint> _equityPoints = Array.Empty<NavPoint>();

    private string _equitySummaryText = "还没有成交记录，无法还原净值曲线";

    private DateTime _equityLoadedAt = DateTime.MinValue;

    private string _equityFingerprint = string.Empty;

    private int _equityRequestId;

    private List<AlertRule> _alerts = new();

    private string _alertStatusText = "还没有提醒规则";

    private AlertSymbolOption? _selectedAlertSymbol;

    private AlertKindOption? _selectedAlertKind;

    private decimal? _alertThresholdInput;

    private decimal? _alertMaInput = 20m;

    private string _alertNoteInput = string.Empty;

    private string? _editingAlertId;

    /// <summary>各标的最近一次有效实时价（持仓/自选/提醒共用）。</summary>
    private readonly Dictionary<string, double> _latestPrices = new(StringComparer.OrdinalIgnoreCase);

    private string _toastText = string.Empty;

    private bool _isToastVisible;

    private System.Timers.Timer? _toastTimer;

    private decimal? _editTodayBuyShares = 0m;

    private decimal? _editTodayBuyPrice = 0m;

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

        try
        {
            var dir = settingsDirectory();
            if (!string.IsNullOrWhiteSpace(dir))
            {
                _service.Market.Cache ??= new BarCache(System.IO.Path.Combine(dir, "cache"));
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("挂载本地行情缓存失败", ex);
        }
        _sourceProvider = sourceProvider;
        _requestSave = requestSave;
        _settingsDirectory = settingsDirectory;

        BuildColumns();

        RefreshCommand = new AsyncRelayCommand(_ => RefreshAsync(), _ => !IsBusy);
        SaveHoldingCommand = new AsyncRelayCommand(_ => SaveHoldingAsync(), _ => !IsBusy);
        RemoveHoldingCommand = new RelayCommand(_ => RemoveHolding(), _ => _holdings.Count > 0);
        ConfirmRemoveHoldingCommand = new RelayCommand(_ => ConfirmRemoveHolding());
        CancelRemoveHoldingCommand = new RelayCommand(_ => ClearPendingRemoveHolding());
        ShowAllColumnsCommand = new RelayCommand(_ => SetAllColumns(true));
        ResetColumnsCommand = new RelayCommand(_ => ResetColumns());
        OpenSettingsFolderCommand = new RelayCommand(_ => OpenSettingsFolder());
        ToggleMonitorCommand = new RelayCommand(_ => ToggleMonitor());
        // 按钮始终可用：盯盘时每 2 秒刷新一次会让按钮反复变灰，看起来像在闪
        RefreshQuoteCommand = new AsyncRelayCommand(_ => RefreshQuoteAsync(), _ => true);
        ReloadConfigCommand = new RelayCommand(_ => ReloadFromDisk());
        AddDealCommand = new RelayCommand(_ => AddDeal());
        RemoveDealCommand = new RelayCommand(p => { if (p is DealRow r) { RemoveDeal(r); } });
        RebuildHoldingsCommand = new RelayCommand(_ => RebuildHoldingsFromTrades());
        SaveAlertCommand = new RelayCommand(_ => SaveAlert());
        EditAlertCommand = new RelayCommand(p => { if (p is AlertRow row) BeginEditAlert(row); });
        CancelAlertEditCommand = new RelayCommand(_ => ClearAlertEditor());
        ClearCacheCommand = new RelayCommand(_ => ClearBarCache());
        RemoveAlertCommand = new RelayCommand(p => { if (p is AlertRow r) { RemoveAlert(r); } });
        ToggleAlertCommand = new RelayCommand(p => { if (p is AlertRow r) { ToggleAlert(r); } });
        AddWatchCommand = new AsyncRelayCommand(_ => AddWatchAsync());
        RemoveWatchCommand = new RelayCommand(RemoveWatch);
        OpenWatchCommand = new AsyncRelayCommand(p => OpenWatchAsync(p));
        RefreshSectorsCommand = new AsyncRelayCommand(_ => RefreshSectorsAsync(manual: true));
        RefreshLadderCommand = new AsyncRelayCommand(_ => RefreshLimitUpAsync(manual: true));
        SetSectorSortCommand = new RelayCommand(p => SectorSortMode = p as string ?? "up");
        RefreshNewsCommand = new AsyncRelayCommand(_ => RefreshNewsAsync(), _ => !IsNewsBusy);
        OpenNewsCommand = new RelayCommand(OpenNews);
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

        SelectedAlertKind = AlertKindOptions[0];
        RefreshPlaceholders();
    }

    // ==================== 命令 ====================

    /// <summary>重新拉取行情并计算。</summary>
    public AsyncRelayCommand RefreshCommand { get; }

    /// <summary>保存编辑器中的持仓（存在则更新，不存在则新增）。</summary>
    public AsyncRelayCommand SaveHoldingCommand { get; }

    /// <summary>删除编辑器中的标的持仓。</summary>
    public RelayCommand RemoveHoldingCommand { get; }

    /// <summary>二次确认后真正删除持仓。</summary>
    public RelayCommand ConfirmRemoveHoldingCommand { get; }

    /// <summary>取消删除持仓。</summary>
    public RelayCommand CancelRemoveHoldingCommand { get; }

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

    /// <summary>记一笔成交（用左侧编辑区，默认买入）。</summary>
    public RelayCommand AddDealCommand { get; }

    /// <summary>删除一条成交记录。</summary>
    public RelayCommand RemoveDealCommand { get; }

    /// <summary>按成交记录重算持仓。</summary>
    public RelayCommand RebuildHoldingsCommand { get; }

    /// <summary>保存（新增或修改）一条提醒策略。</summary>
    public RelayCommand SaveAlertCommand { get; }

    /// <summary>把一条已有提醒载入编辑器。</summary>
    public RelayCommand EditAlertCommand { get; }

    /// <summary>取消编辑，回到新增模式。</summary>
    public RelayCommand CancelAlertEditCommand { get; }

    /// <summary>清空本地日线缓存。</summary>
    public RelayCommand ClearCacheCommand { get; }

    /// <summary>删除提醒。</summary>
    public RelayCommand RemoveAlertCommand { get; }

    /// <summary>启用/停用提醒。</summary>
    public RelayCommand ToggleAlertCommand { get; }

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
    private bool _isNetworkDown;

    /// <summary>行情接口不可用（断网 / 限流）：界面顶部显示提示条。</summary>
    public bool IsNetworkDown
    {
        get => _isNetworkDown;
        private set => SetProperty(ref _isNetworkDown, value);
    }
    /// <summary>版本信息（关于卡片用）。</summary>
    public string VersionText
    {
        get
        {
            var version = typeof(PortfolioViewModel).Assembly.GetName().Version;
            var text = version is null ? "1.0" : $"{version.Major}.{version.Minor}.{version.Build}";
            return $"版本 {text} · 数据仅存本机";
        }
    }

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


    /// <summary>成交记录（按时间倒序展示）。</summary>
    public ObservableCollection<DealRow> DealRows { get; } = new();

    /// <summary>成交汇总（按标的，含已实现盈亏）。</summary>
    public ObservableCollection<DealStatRow> DealStats { get; } = new();

    /// <summary>成交统计一行文本。</summary>
    public string DealSummaryText
    {
        get => _dealSummaryText;
        private set => SetProperty(ref _dealSummaryText, value);
    }

    /// <summary>成交记录原始数据（持久化 / 结算用）。</summary>
    public IReadOnlyList<TradeEntry> Trades => _trades;

    /// <summary>提醒规则（表格行）。</summary>
    public ObservableCollection<AlertRow> AlertRows { get; } = new();

    /// <summary>提醒状态行。</summary>
    public string AlertStatusText
    {
        get => _alertStatusText;
        private set => SetProperty(ref _alertStatusText, value);
    }

    /// <summary>通知气泡文本。</summary>
    public string ToastText
    {
        get => _toastText;
        private set => SetProperty(ref _toastText, value);
    }

    /// <summary>通知气泡是否显示。</summary>
    public bool IsToastVisible
    {
        get => _isToastVisible;
        private set => SetProperty(ref _isToastVisible, value);
    }

    /// <summary>提醒规则原始数据（持久化用）。</summary>
    public IReadOnlyList<AlertRule> Alerts => _alerts;

    // ==================== 提醒策略编辑器 ====================

    /// <summary>可选标的：持仓、自选和已有提醒的并集。</summary>
    public ObservableCollection<AlertSymbolOption> AlertSymbolOptions { get; } = new();

    /// <summary>支持的四类提醒条件。</summary>
    public IReadOnlyList<AlertKindOption> AlertKindOptions { get; } = new[]
    {
        new AlertKindOption(AlertKind.PriceAbove, "价格 ≥"),
        new AlertKindOption(AlertKind.PriceBelow, "价格 ≤"),
        new AlertKindOption(AlertKind.Deviation, "偏离率 ±"),
        new AlertKindOption(AlertKind.AbnormalLine, "异动线"),
    };

    public AlertSymbolOption? SelectedAlertSymbol
    {
        get => _selectedAlertSymbol;
        set => SetProperty(ref _selectedAlertSymbol, value);
    }

    public AlertKindOption? SelectedAlertKind
    {
        get => _selectedAlertKind;
        set
        {
            if (SetProperty(ref _selectedAlertKind, value))
            {
                OnPropertyChanged(nameof(IsDeviationAlertKind), nameof(AlertThresholdEnabled),
                    nameof(AlertThresholdLabel));
            }
        }
    }

    public decimal? AlertThresholdInput
    {
        get => _alertThresholdInput;
        set => SetProperty(ref _alertThresholdInput, value);
    }

    public decimal? AlertMaInput
    {
        get => _alertMaInput;
        set => SetProperty(ref _alertMaInput, value);
    }

    public string AlertNoteInput
    {
        get => _alertNoteInput;
        set => SetProperty(ref _alertNoteInput, value);
    }

    /// <summary>是否正在修改已有规则；为 null 时保存会新增一条。</summary>
    public bool IsEditingAlert => !string.IsNullOrWhiteSpace(_editingAlertId);

    public string AlertEditorTitle => IsEditingAlert ? "编辑提醒策略" : "新增提醒策略";

    public string AlertSaveButtonText => IsEditingAlert ? "保存修改" : "添加策略";

    public bool IsDeviationAlertKind => SelectedAlertKind?.Kind == AlertKind.Deviation;

    public bool AlertThresholdEnabled => SelectedAlertKind?.Kind is AlertKind.PriceAbove
        or AlertKind.PriceBelow or AlertKind.Deviation;

    public string AlertThresholdLabel => SelectedAlertKind?.Kind switch
    {
        AlertKind.PriceAbove or AlertKind.PriceBelow => "目标价（元）",
        AlertKind.Deviation => "偏离阈值（%）",
        _ => "无需阈值",
    };

    public bool HasAlertSymbols => AlertSymbolOptions.Count > 0;

    public bool HasAlertRows => AlertRows.Count > 0;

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

    /// <summary>今天买入的股数（0 表示今天没有买入）。</summary>
    public decimal? EditTodayBuyShares
    {
        get => _editTodayBuyShares;
        set => SetProperty(ref _editTodayBuyShares, value);
    }

    /// <summary>今天买入的成交均价。</summary>
    public decimal? EditTodayBuyPrice
    {
        get => _editTodayBuyPrice;
        set => SetProperty(ref _editTodayBuyPrice, value);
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
        private set
        {
            if (SetProperty(ref _sourceText, value))
            {
                OnPropertyChanged(nameof(HasSourceText));
            }
        }
    }

    /// <summary>数据源标签是否有文案（无持仓 / 未刷新时不显示空胶囊）。</summary>
    public bool HasSourceText => !string.IsNullOrWhiteSpace(_sourceText);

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

    public string EmptyHint => "还没有持仓数据。点右下角「＋」（桌面在左侧面板）填写代码、成本、数量，点「保存持仓」后刷新行情。";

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
        var catalogIndex = 0;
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
                // 新增卡片（如「组合净值」）在旧配置里没有顺序：用目录顺序占位，
                // 否则会被排到最后，看起来像"新卡片跑到底部"
                Order = setting?.Order ?? catalogIndex,
            });
            catalogIndex++;
        }

        // 已保存的卡片按其顺序排；新卡片按目录位置插入（Order 相同保持稳定顺序）
        ordered = ordered
            .OrderBy(w => map.TryGetValue(w.Id, out var s) ? s.Order : Array.FindIndex(LayoutCatalog.Defaults.ToArray(), d => d.Id == w.Id))
            .ThenBy(w => map.ContainsKey(w.Id) ? 0 : 1)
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
        ClearPendingRemoveHolding();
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
                TodayBuyShares = entry.TodayBuyShares,
                TodayBuyPrice = entry.TodayBuyPrice,
            });
        }

        _suppressSave = true;
        MaPeriodValue = settings.MaPeriod;
        BuyDeviationValue = (decimal)settings.BuyDeviation;
        SellDeviationValue = (decimal)settings.SellDeviation;
        IntervalSeconds = settings.RealtimeIntervalSeconds > 0 ? settings.RealtimeIntervalSeconds : 1;
        _suppressSave = false;
        _autoMonitor = settings.RealtimeEnabled;
        _monitorWanted = _autoMonitor;
        _monitorStoppedByUser = false;
        _monitorPausedForBackground = false;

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
        RebuildSymbols();
        RefreshAlertSymbolOptions();
        if (_holdings.Count == 0)
        {
            ShowEmptyPortfolioState(setStatus: false);
        }
    }

    /// <summary>
    /// 删除最后一只持仓 / 导入空配置后，清空上一份快照驱动的表格、合计、风险、因子与净值曲线，
    /// 避免「已删除但页面仍停在旧持仓」持续到重启或下一拍监测。
    /// </summary>
    private void ShowEmptyPortfolioState(bool setStatus = true)
    {
        _snapshot = null;
        // 删除最后一只 / 导入空配置：清掉日线缓存并重建标的列表，否则 600ms 轮询会继续用旧标的回写界面。
        _series.Clear();
        RebuildSymbols();
        _refreshGeneration++;
        _refreshPending = false;
        Rows.Clear();
        _rowCache.Clear();
        _rowLayoutKey = string.Empty;
        HasRows = false;
        TotalCells.Clear();
        _totalCache.Clear();
        _totalLayoutKey = string.Empty;
        RefreshPlaceholders();
        SummaryText = "还没有持仓 · 录入成本与数量后开始统计";
        SourceText = string.Empty;
        LastUpdatedText = string.Empty;
        _totalProfitText = "—";
        _totalDayText = "今日 —";
        _totalProfitBrush = Palette.Muted;
        OnPropertyChanged(nameof(TotalProfitText), nameof(TotalDayText), nameof(TotalProfitBrush));
        RiskItems.Clear();
        RiskCaption = "基于近 250 个交易日与当前持仓份额测算";
        FactorRows.Clear();
        FactorItems.Clear();
        FactorCaption = "因子诊断基于现有日线与实时价测算（价量因子，不含基本面）";
        FactorSummaryText = "读取持仓与日线后显示持仓体检结论。";
        EquityPoints = Array.Empty<NavPoint>();
        EquitySummaryText = "还没有持仓：添加一只股票后就能看到净值曲线。";
        EquityNoteText = string.Empty;
        EquityReturnText = "—";
        EquityBenchmarkText = "—";
        EquityDrawdownText = "—";
        EquityWinRateText = "—";
        _equityLoadedAt = default;
        _equityFingerprint = string.Empty;
        _equityRequestId++;
        OnPropertyChanged(nameof(EquityReturnText), nameof(EquityBenchmarkText), nameof(EquityDrawdownText), nameof(EquityWinRateText));
        if (setStatus)
        {
            StatusText = "还没有持仓，点「＋」或「☰ 面板」添加第一只";
            StatusBrush = Palette.Warn;
        }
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
            // 保存的是「监测意图」而非瞬时状态：后台暂停 / 交易时段自动启动的保存不能把上次开启的监测写没。
            RealtimeEnabled = _monitorWanted && !_monitorStoppedByUser,
            RealtimeIntervalSeconds = IntervalSeconds,
            Holdings = _holdings
                .Select(h => new HoldingEntry { Symbol = h.Symbol, Name = h.Name, Cost = h.Cost, Shares = h.Shares, TodayBuyShares = h.TodayBuyShares, TodayBuyPrice = h.TodayBuyPrice })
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
        Add("cost", "成本", 84, TextAlignment.Right, "基础", "你录入的每股成本价");
        Add("shares", "数量", 92, TextAlignment.Right, "基础", "你录入的持有数量");
        Add("price", "现价", 84, TextAlignment.Right, "基础", "最新交易日收盘价");
        Add("value", "市值", 112, TextAlignment.Right, "基础", "现价 × 数量");
        Add("costValue", "成本额", 112, TextAlignment.Right, "基础", "成本价 × 数量");

        Add("profit", "盈亏", 114, TextAlignment.Right, "收益", "（现价 − 成本）× 数量，持有至今的浮动盈亏");
        Add("profitRate", "盈亏率", 98, TextAlignment.Right, "收益", "盈亏 ÷ 成本额");
        Add("profitBeforeMonth", "上月前累计", 116, TextAlignment.Right, "收益", "总盈亏 − 本月浮动，即买入至上月最后一个交易日的累计");
        Add("dayProfit", "今日盈亏", 114, TextAlignment.Right, "收益", "（现价 − 上一交易日收盘）× 数量");
        Add("dayChange", "日涨幅", 84, TextAlignment.Right, "收益", "现价 ÷ 上一交易日收盘 − 1");
        Add("monthProfit", "本月浮动", 114, TextAlignment.Right, "收益", "（现价 − 上月最后一个交易日收盘）× 数量，只反映本月价格变化");
        Add("monthChange", "月涨幅", 84, TextAlignment.Right, "收益", "现价 ÷ 上月最后一个交易日收盘 − 1");
        Add("monthBase", "月基准价", 92, TextAlignment.Right, "收益", "上月最后一个交易日的收盘价，本月浮动的计算基准");

        Add("r5", "5 日", 76, TextAlignment.Right, "周期", "近 5 个交易日涨跌幅");
        Add("r10", "10 日", 76, TextAlignment.Right, "周期", "近 10 个交易日涨跌幅");
        Add("r20", "20 日", 76, TextAlignment.Right, "周期", "近 20 个交易日涨跌幅");
        Add("r60", "60 日", 76, TextAlignment.Right, "周期", "近 60 个交易日涨跌幅");

        Add("volume", "成交量", 106, TextAlignment.Right, "量能", "最新交易日成交量（原始单位，各数据源可能不同）");
        Add("avgVolume", "5 日均量", 106, TextAlignment.Right, "量能", "前 5 个交易日的平均成交量（不含当日）");
        Add("volumeRatio", "量比", 72, TextAlignment.Right, "量能", "当日成交量 ÷ 前 5 日均量");

        Add("deviation", "偏离率", 86, TextAlignment.Right, "偏离率", "（现价 − MA N）/ MA N × 100，N 可在左侧配置");
        Add("ma", "均线值", 88, TextAlignment.Right, "偏离率", "配置周期 N 的收盘价简单移动平均");
        Add("signal", "信号", 82, TextAlignment.Center, "偏离率", "偏离率 ≤ 买入阈值为买入区；≥ 卖出阈值为卖出区");

        Add("weight", "仓位", 72, TextAlignment.Right, "其他", "个股市值 ÷ 组合总市值");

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
        // 每次调用都代表一份更新后的持仓视图；在途的旧请求返回后不得再覆盖界面。
        var refreshGeneration = ++_refreshGeneration;
        EnsureBarCache();
        UpdateBarCacheText();

        if (IsBusy)
        {
            // 不能直接丢掉这次刷新（例如导入配置 / 改完持仓正好撞上后台刷新），结束后补跑一次。
            _refreshPending = true;
            return;
        }

        if (_holdings.Count == 0)
        {
            ShowEmptyPortfolioState();
            return;
        }

        IsBusy = true;
        // 复制一份持仓快照：BuildDetailedAsync 在 await 期间用户可能继续增删，直接枚举 _holdings 会抛「集合已修改」。
        var holdingsSnapshot = _holdings.ToList();
        StatusText = $"正在获取 {holdingsSnapshot.Count} 只标的的行情…";
        StatusBrush = Palette.Warn;
        var stopwatch = Stopwatch.StartNew();

        try
        {
            var source = _sourceProvider();
            var result = await _service
                .BuildDetailedAsync(holdingsSnapshot, BuildOptions(), source.Mode, source.ProviderId)
                .ConfigureAwait(true);

            if (refreshGeneration != _refreshGeneration)
            {
                return;
            }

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
            if (_refreshPending)
            {
                _refreshPending = false;
                _ = RefreshAsync();
            }
        }
    }

    private bool _refreshPending;

    /// <summary>刷新代号：删空持仓 / 新刷新开始时递增，让在途的旧快照结果失效。</summary>
    private int _refreshGeneration;

    private void ApplySnapshot(PortfolioSnapshot snapshot, TimeSpan elapsed)
    {
        _snapshot = snapshot;

        Render(snapshot);
        EvaluateAlerts();
        UpdateBarCacheText();
        _ = LoadEquityCurveAsync();

        // 全量刷新（手动刷新 / 启动 / 改持仓）才做的重活：指数概览、风险指标
        _ = RefreshOverviewAsync();
        _ = UpdateRiskAsync();
        _ = UpdateFactorsAsync();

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
            ("总市值", Format.Money(totals.MarketValue), $"持仓 {totals.Count} 只 · 失败 {totals.ErrorCount} 只", Palette.Text, Palette.Accent),
            ("总成本", Format.Money(totals.CostValue), "按录入成本价计算", Palette.Text, Palette.Muted),
            ("总盈亏", SignedMoney(totals.Profit), $"收益率 {Format.Percent(totals.ProfitRate)}", Palette.Tone(totals.Profit), Palette.Tone(totals.Profit)),
            ("今日盈亏", SignedMoney(totals.DayProfit),
                $"较昨收 {Format.Percent(totals.DayChangeRate)} · 昨收市值 {Format.Money(totals.MarketValue - totals.DayProfit)}",
                Palette.Tone(totals.DayProfit), Palette.Warn),
            ("本月至今", SignedMoney(totals.MonthProfit),
                $"较 {Format.Date(monthBaseDate)} 收盘 · {Format.Percent(totals.MonthChangeRate)}",
                Palette.Tone(totals.MonthProfit), Palette.Violet),
            ("涨跌分布", $"{totals.UpCount} ↑  {totals.DownCount} ↓", $"行情日 {Format.Date(totals.AsOf)}", Palette.Text, Palette.Accent),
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
        if (Sectors.Count == 0 && DateTime.Now >= _sectorsRetryAfter)
        {
            _ = RefreshSectorsAsync();
        }
        if (Ladders.Count == 0 && DateTime.Now >= _laddersRetryAfter)
        {
            _ = RefreshLimitUpAsync();
        }

        // 注意：这里不再触发 RefreshOverviewAsync / UpdateRiskAsync。
        // 它们会发网络请求、算 250 日风险指标，放在 Render 里等于每个行情节拍（2 秒）都算一遍，
        // 是刷新卡顿的元凶之一。改为只在「全量刷新」时调用（见 ApplySnapshot）。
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
        ClearPendingRemoveHolding();
        var existing =
            _holdings.FirstOrDefault(h => string.Equals(h.Symbol, symbol, StringComparison.OrdinalIgnoreCase));
        if (existing is null)
        {
            return false;
        }

        _holdings.Remove(existing);
        _requestSave();
        HoldingsChanged?.Invoke(this, EventArgs.Empty);
        if (_holdings.Count == 0)
        {
            ShowEmptyPortfolioState();
        }
        else
        {
            _ = RefreshAsync();
        }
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

    /// <summary>组合净值曲线点（账户 + 基准）。</summary>
    public IReadOnlyList<NavPoint> EquityPoints
    {
        get => _equityPoints;
        private set
        {
            if (SetProperty(ref _equityPoints, value))
            {
                OnPropertyChanged(nameof(HasEquity));
            }
        }
    }

    private string _barCacheText = "本地缓存：未启用";

    /// <summary>本地缓存概况文本。</summary>
    public string BarCacheText
    {
        get => _barCacheText;
        private set => SetProperty(ref _barCacheText, value);
    }

    /// <summary>是否有净值曲线。</summary>
    public bool HasEquity => _equityPoints.Count > 1;

    private string _equityNoteText = string.Empty;

    /// <summary>净值口径说明（无成交记录时提示按当前持仓回溯）。</summary>
    public string EquityNoteText
    {
        get => _equityNoteText;
        private set => SetProperty(ref _equityNoteText, value);
    }

    /// <summary>净值复盘一行文本。</summary>
    public string EquitySummaryText
    {
        get => _equitySummaryText;
        private set => SetProperty(ref _equitySummaryText, value);
    }

    /// <summary>区间收益（账户）。</summary>
    public string EquityReturnText { get; private set; } = "—";

    /// <summary>同期基准收益。</summary>
    public string EquityBenchmarkText { get; private set; } = "—";

    /// <summary>最大回撤。</summary>
    public string EquityDrawdownText { get; private set; } = "—";

    /// <summary>上涨交易日占比。</summary>
    public string EquityWinRateText { get; private set; } = "—";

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

    // ==================== 持仓因子诊断 ====================

    private bool _showHelpHints = true;

    /// <summary>是否显示参数旁的新手说明；与设置页的开关同步（默认打开）。</summary>
    public bool ShowHelpHints
    {
        get => _showHelpHints;
        set
        {
            if (SetProperty(ref _showHelpHints, value))
            {
                HelpHints.Current.IsVisible = value;
            }
        }
    }

    private bool _factorBusy;

    private string _factorCaption = "基于现有日线与实时价测算（价量因子，不含基本面）";

    private string _factorSummaryText = "读取持仓与日线后显示持仓体检结论。";

    /// <summary>因子诊断的一只持仓一行。</summary>
    public ObservableCollection<FactorRowVm> FactorRows { get; } = new();

    /// <summary>组合层集中度 / 风险贡献摘要卡片。</summary>
    public ObservableCollection<StatItem> FactorItems { get; } = new();

    public string FactorCaption
    {
        get => _factorCaption;
        private set => SetProperty(ref _factorCaption, value);
    }

    public string FactorSummaryText
    {
        get => _factorSummaryText;
        private set => SetProperty(ref _factorSummaryText, value);
    }

    /// <summary>
    /// 因子诊断：全是价量因子，用当前持仓的日线快照计算，不消耗额外接口；
    /// 综合分只表示当前持仓组内的相对排名，不是收益预测。
    /// </summary>
    private async Task UpdateFactorsAsync()
    {
        if (_factorBusy || _series.Count == 0 || _holdings.Count == 0)
        {
            return;
        }

        _factorBusy = true;
        try
        {
            var inputs = new List<FactorInput>();
            foreach (var holding in _holdings)
            {
                if (!SymbolParser.TryParse(holding.Symbol, out var info, out _)
                    || !_series.TryGetValue(info.TencentId, out var series)
                    || series.Bars.Count < 2)
                {
                    continue;
                }

                var metric = _snapshot?.Holdings.FirstOrDefault(h =>
                    string.Equals(h.Symbol, info.TencentId, StringComparison.OrdinalIgnoreCase));
                var price = metric is { HasError: false, Price: > 0 } ? metric.Price : series.Bars[^1].Close;
                var name = !string.IsNullOrWhiteSpace(metric?.Name)
                    ? metric!.Name
                    : !string.IsNullOrWhiteSpace(holding.Name) ? holding.Name : info.TencentId;
                inputs.Add(new FactorInput(info.TencentId, name, holding.Shares, price, series));
            }

            BarSeries? benchmark = null;
            try
            {
                if (SymbolParser.TryParse("sh000300", out var bench, out _))
                {
                    if (!_riskBenchmark.TryGetValue(bench.TencentId, out benchmark))
                    {
                        benchmark = await _service.LoadSeriesAsync(bench).ConfigureAwait(true);
                        if (benchmark is not null)
                        {
                            _riskBenchmark[bench.TencentId] = benchmark;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                AppLog.Error("加载因子基准失败", ex);
            }

            var report = FactorAnalyzer.Compute(inputs, benchmark);
            FactorRows.Clear();
            foreach (var row in report.Rows)
            {
                FactorRows.Add(FactorRowVm.From(row));
            }

            if (report.Rows.Count == 0)
            {
                FactorItems.Clear();
                FactorCaption = "没有可用于因子诊断的日线数据";
                FactorSummaryText = "请先刷新行情，至少需要 2 个交易日的日线。";
                return;
            }

            var s = report.Summary;
            var stats = new (string Label, string Value, string Sub, IBrush Brush)[]
            {
                ("最大权重", $"{s.Top1Weight:0.0}%", $"前五 {s.Top5Weight:0.0}%", s.Top1Weight >= 50d ? Palette.Warn : Palette.Accent),
                ("HHI 集中度", $"{s.Hhi:0.00}", $"等效持仓 {s.EffectiveCount:0.0} 只", Palette.Violet),
                ("组合波动", s.PortfolioVolatility is { } pv ? $"{pv:0.0}%" : "—", "近60日协方差 · 年化", Palette.Warn),
                ("加权 Beta", s.WeightedBeta is { } beta ? $"{beta:0.00}" : "—", "相对沪深300 · 250日", Palette.Violet),
                ("风险贡献最高", s.TopRiskContribution is { } trc ? $"{trc:0.0}%" : "—", s.TopRiskName.Length > 0 ? s.TopRiskName : "协方差数据不足", Palette.Warn),
                ("数据截至", s.AsOf == default ? "—" : $"{s.AsOf:MM-dd}", $"共 {s.Count} 只有效持仓", Palette.Accent),
            };

            if (FactorItems.Count != stats.Length)
            {
                FactorItems.Clear();
                foreach (var _ in stats)
                {
                    FactorItems.Add(new StatItem());
                }
            }

            for (var i = 0; i < stats.Length; i++)
            {
                FactorItems[i].Label = stats[i].Label;
                FactorItems[i].Value = stats[i].Value;
                FactorItems[i].Sub = stats[i].Sub;
                FactorItems[i].ValueBrush = stats[i].Brush;
                FactorItems[i].AccentBrush = stats[i].Brush;
            }

            FactorSummaryText = s.Count <= 1
                ? "当前只有 1 只有效持仓：集中度 100%，增加持仓数量后组内因子比较才更有意义。"
                : s.Top1Weight >= 50d
                    ? $"集中度偏高：第一大持仓权重 {s.Top1Weight:0.0}%，等效仅 {s.EffectiveCount:0.0} 只；关注单票波动对组合的影响。"
                    : s.Top1Weight >= 30d
                        ? $"集中度中等：第一大持仓权重 {s.Top1Weight:0.0}%，等效持仓 {s.EffectiveCount:0.0} 只。"
                        : $"集中度相对分散：第一大持仓权重 {s.Top1Weight:0.0}%，等效持仓 {s.EffectiveCount:0.0} 只。";
            FactorCaption = $"基于 {s.AsOf:yyyy-MM-dd} 收盘日线、当前份额与现价；波动/夏普按250交易日年化（无风险利率 2%）；RS 与 Beta 相对沪深300";
        }
        catch (Exception ex)
        {
            AppLog.Error("计算持仓因子失败", ex);
            FactorCaption = "因子诊断计算失败：" + ex.Message;
        }
        finally
        {
            _factorBusy = false;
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
            row.PrevClose = holding.PrevClose;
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

    private RiskMetrics? _lastRisk;

    // ==================== 涨停 / 异动推演 ====================

    private string _limitUpTitle = "涨停分析";

    private string _limitUpRule = "选中一只标的后显示";

    private string _limitUpSummary = string.Empty;

    /// <summary>推演表（未来 10 个交易日）。</summary>
    public ObservableCollection<LimitUpRow> LimitUpRows { get; } = new();

    /// <summary>异动线（移动窗口，10 日 / 30 日）。</summary>
    public ObservableCollection<AbnormalRowVm> AbnormalRows { get; } = new();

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

    private string _limitUpHeadline = "选中一只标的后显示";

    /// <summary>异动结论（高亮一行）。</summary>
    public string LimitUpHeadline
    {
        get => _limitUpHeadline;
        private set => SetProperty(ref _limitUpHeadline, value);
    }

    private IBrush _limitUpHeadlineTone = Palette.Muted;

    /// <summary>结论颜色。</summary>
    public IBrush LimitUpHeadlineTone
    {
        get => _limitUpHeadlineTone;
        private set => SetProperty(ref _limitUpHeadlineTone, value);
    }

    /// <summary>
    /// 异动空间：用过去 30 个交易日的真实收盘，逐日推演 T+1..T+10 的异动价与可涨空间。
    /// 约束价取 10 日 / 30 日规则中更低的触发价（先触发者），
    /// 最大绕异动点数 = 未来 10 日中「该日异动价 − 当前价」的最大值。
    /// </summary>
    private void UpdateLimitUpAnalysis(string symbol, string name, double prevClose, double currentPrice = 0, IReadOnlyList<Bar>? bars = null)
    {
        LimitUpRows.Clear();
        AbnormalRows.Clear();

        if (bars is null || bars.Count < 11 || (prevClose <= 0 && currentPrice <= 0))
        {
            LimitUpTitle = "异动空间";
            LimitUpRule = "历史数据不足（至少需要 11 个交易日看 10 日规则）";
            LimitUpSummary = string.Empty;
            LimitUpHeadline = "等待数据";
            LimitUpHeadlineTone = Palette.Muted;
            return;
        }

        var now = currentPrice > 0 ? currentPrice : prevClose;
        var analysis = AbnormalLineAnalyzer.AnalyzeSpace(bars, now, symbol, 10, bars[^1].Date);

        LimitUpTitle = $"{name} 异动空间";
        LimitUpRule = bars.Count >= 31
            ? $"近30日 {analysis.Gain30Percent:+0.00;-0.00}% · 日均 {analysis.AvgDailyPercent:+0.00;-0.00}% · 现价 {now:0.00}"
            : $"近30日数据不足 · 现价 {now:0.00}";

        foreach (var row in analysis.Days)
        {
            AbnormalRows.Add(new AbnormalRowVm(
                $"T+{row.Day} · {row.Date:MM-dd}",
                row.RulePrice > 0 ? row.RulePrice.ToString("0.00") : "—",
                row.RulePrice > 0 ? row.SpacePoints.ToString("0.00") : "—",
                row.RulePrice > 0 ? $"{row.SpacePercent:0.00}%" : "—",
                row.RuleText,
                row.IsHit,
                analysis.HasMax && row.Day == analysis.MaxDay));
        }

        var next = analysis.NextDay;
        LimitUpHeadline = analysis.HasMax && analysis.MaxSpacePoints > 0
            ? $"未来10日最大绕异动点数 {analysis.MaxSpacePoints:0.00} 元（{analysis.MaxSpacePercent:0.00}%），T+{analysis.MaxDay} {analysis.MaxDate:MM-dd}"
            : analysis.IsNowHit
                ? "当前价已触及异动约束，未来10日可绕空间为 0"
                : "未来10日暂无可绕异动空间";
        LimitUpHeadlineTone = analysis.IsNowHit
            ? Palette.Up
            : analysis.MaxSpacePoints > 0 ? Palette.Accent : Palette.Muted;

        LimitUpSummary = string.Join("　", new[]
        {
            analysis.IsNowHit && analysis.CurrentRulePrice > 0 ? $"当前已触及 {analysis.CurrentRulePrice:0.00} 异动价" : string.Empty,
            next is { RulePrice: > 0 }
                ? $"T+1 异动价 {next.RulePrice:0.00}（{next.RuleText}），可涨 {next.SpacePoints:0.00} 元 / {next.SpacePercent:0.00}%"
                : string.Empty,
            bars.Count >= 31 ? string.Empty : "不足31个交易日，仅按10日规则推演",
            $"约束：{analysis.RuleBasis}（取先触发者）",
        }.Where(s => s.Length > 0));
    }
        // ==================== 涨停 / 异动推演 ====================
    /// <summary>刷新大盘指数、成交额与涨停概览（浮窗 / 大屏用）。</summary>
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
        RefreshAlertSymbolOptions();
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
        RefreshAlertSymbolOptions();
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
        RefreshAlertSymbolOptions();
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
        // 切换标的时不能因为上一只的请求还在进行就直接丢弃新请求（否则旧标的的资讯会一直留着）。
        var requestId = ++_newsRequestId;
        IsNewsBusy = true;
        NewsStatus = "正在加载 " + keyword + " 的相关文章…";

        try
        {
            var items = await _newsSource.SearchAsync(keyword, 12).ConfigureAwait(true);
            if (requestId != _newsRequestId)
            {
                return;
            }

            NewsList.Clear();
            foreach (var item in items)
            {
                NewsList.Add(new NewsRow { Item = item });
            }

            NewsStatus = items.Count == 0
                ? "没有找到相关文章（可换个关键词或稍后再试）"
                : $"{keyword} · 最近 {items.Count} 条";
        }
        catch (Exception ex)
        {
            if (requestId != _newsRequestId)
            {
                return;
            }

            NewsStatus = "加载失败：" + ex.Message;
            AppLog.Error("加载资讯失败", ex);
        }
        finally
        {
            if (requestId == _newsRequestId)
            {
                IsNewsBusy = false;
            }
        }
    }

    private void OpenNews(object? parameter)
    {
        var row = parameter as NewsRow ?? NewsList.FirstOrDefault();
        if (row is null || string.IsNullOrWhiteSpace(row.Item.Url))
        {
            return;
        }

        if (!Uri.TryCreate(row.Item.Url, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            AppLog.Info("已拒绝打开非 http(s) 资讯链接");
            return;
        }

        try
        {
            if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsMacOS())
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri.AbsoluteUri)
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
    private async Task RefreshStockSectorAsync(SymbolInfo info, int requestId)
    {
        try
        {
            var market = info.TencentId.StartsWith("sh", StringComparison.OrdinalIgnoreCase) ? "1" : "0";
            var url = $"https://push2.eastmoney.com/api/qt/stock/get?secid={market}.{info.Code}&fields=f127,f128,f140";
            using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
            client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 StockLab/1.0");
            client.DefaultRequestHeaders.TryAddWithoutValidation("Referer", "https://quote.eastmoney.com/");

            var body = await client.GetStringAsync(url).ConfigureAwait(true);
            if (!IsCurrentDetailRequest(requestId))
            {
                return;
            }

            var node = System.Text.Json.Nodes.JsonNode.Parse(body);
            var industry = node?["data"]?["f127"]?.GetValue<string>();
            var leader = node?["data"]?["f128"]?.GetValue<string>();

            if (string.IsNullOrWhiteSpace(industry))
            {
                if (IsCurrentDetailRequest(requestId))
                {
                    StockSectorText = string.Empty;
                }

                return;
            }

            var matched = _sectorAll.FirstOrDefault(s => industry.Contains(s.Name) || s.Name.Contains(industry));
            var suffix = matched is not null ? $" · 板块 {matched.ChangeText}" : string.Empty;
            var leaderText = string.IsNullOrWhiteSpace(leader) ? string.Empty : $" · 领涨 {leader}";
            if (IsCurrentDetailRequest(requestId))
            {
                StockSectorText = $"{info.Code} 所属：{industry}{suffix}{leaderText}";
            }
        }
        catch (Exception)
        {
            if (IsCurrentDetailRequest(requestId))
            {
                StockSectorText = string.Empty;
            }
        }
    }
    private async Task RefreshDetailExtrasAsync(SymbolInfo info, int requestId)
    {
        try
        {
            var batch = await _realtime.FetchAsync(new[] { info }).ConfigureAwait(true);
            if (!IsCurrentDetailRequest(requestId))
            {
                return;
            }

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
            if (IsCurrentDetailRequest(requestId))
            {
                OrderBookStatus = "盘口加载失败";
            }
        }

        if (!IsCurrentDetailRequest(requestId))
        {
            return;
        }

        await RefreshNewsAsync().ConfigureAwait(true);
        if (!IsCurrentDetailRequest(requestId))
        {
            return;
        }

        await RefreshStockSectorAsync(info, requestId).ConfigureAwait(true);
    }
    // ==================== 今日热门板块 ====================

    private readonly EastmoneySectorSource _sectorSource = new();

    private readonly MarketOverviewService _marketService = new();

    private readonly MarketOverviewService _turnoverService = new();

    private MarketOverview? _overview;

    private LimitUpSnapshot? _limitUp;

    private string _ladderError = string.Empty;

    private bool _isLimitUpBusy;

    /// <summary>上一个交易日的涨停池（昨日连板对照用）。</summary>
    private LimitUpSnapshot? _prevLimitUp;

    private int _prevLadderCount;

    private int _prevPromoted;

    private int _prevFailed;

    private int _prevBroken;

    private IReadOnlyDictionary<string, TurnoverInfo> _turnover =
        new Dictionary<string, TurnoverInfo>(StringComparer.OrdinalIgnoreCase);

    private string _sectorStatus = "正在加载板块行情…";

    private bool _isSectorBusy;

    // 失败退避：板块/涨停池失败后 Render 每 600ms 再触发会持续打接口；失败后 60 秒内不自动重试。
    private static readonly TimeSpan MarketAuxRetryBackoff = TimeSpan.FromSeconds(60);

    private DateTime _sectorsRetryAfter = DateTime.MinValue;

    private DateTime _laddersRetryAfter = DateTime.MinValue;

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

    /// <summary>大盘指数（浮窗底部展示）。</summary>
    public ObservableCollection<IndexRow> IndexRows { get; } = new();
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

    /// <summary>昨日涨停梯队（对照今日，看谁晋级 / 断板）。</summary>
    public ObservableCollection<LadderRow> PrevLadders { get; } = new();

    /// <summary>是否已取到昨日涨停池。</summary>
    public bool HasPrevLadders => PrevLadders.Count > 0;

    /// <summary>昨日涨停池概览。</summary>
    public string PrevLadderCaption => _prevLimitUp is null
        ? "暂无上一交易日涨停池数据"
        : $"上一交易日 {_prevLimitUp.Date} · 涨停 {_prevLimitUp.Total} 家 / 炸板 {_prevLimitUp.FailedTotal} 家 · 最高 {_prevLimitUp.Ladders.FirstOrDefault()?.Stocks.FirstOrDefault()?.Boards ?? 0} 板";

    /// <summary>昨日连板（≥2板）今天的去向：晋级 / 炸板 / 断板。</summary>
    public string LadderCompareText => _prevLimitUp is null
        ? string.Empty
        : $"上一交易日连板 {_prevLadderCount} 只 · 晋级 {_prevPromoted} · 炸板 {_prevFailed} · 断板 {_prevBroken}";

    /// <summary>天梯统计：最高连板。</summary>
    private bool LadderIsToday => _limitUp is not null
        && string.Equals(_limitUp.Date, DateOnly.FromDateTime(DateTime.Today).ToString("yyyyMMdd"), StringComparison.Ordinal);

    private string LadderDateLabel => _limitUp is null
        ? string.Empty
        : LadderIsToday ? _limitUp.Date : $"最近交易日 {_limitUp.Date}";

    /// <summary>天梯概览副标题：日期 + 涨停 / 炸板家数。今日尚未开盘时日期明确标为最近交易日。</summary>
    public string LadderCaption => _limitUp is null
        ? "等待涨停池数据…"
        : $"{LadderDateLabel} · 涨停 {_limitUp.Total} 家 / 炸板 {_limitUp.FailedTotal} 家";
    public string LadderMaxText => _limitUp is null || _limitUp.Total == 0
        ? "--"
        : (_limitUp.Ladders.FirstOrDefault()?.Stocks.FirstOrDefault()?.Boards ?? 0).ToString();

    /// <summary>天梯统计：连板个股数（≥2 板）。</summary>
    public string LadderStockText => _limitUp is null
        ? "--"
        : _limitUp.Ladders.Where(g => g.Stocks.FirstOrDefault()?.Boards >= 2).Sum(g => g.Count).ToString();

    /// <summary>天梯统计：梯队层数。</summary>
    public string LadderGroupText => _limitUp is null ? "--" : _limitUp.Ladders.Count.ToString();

    /// <summary>天梯统计：全市场涨停。</summary>
    public string MarketLimitUpText => _limitUp is null || _limitUp.Total == 0 ? "--" : _limitUp.Total.ToString();

    /// <summary>天梯是否已有数据（空状态用）。</summary>
    public bool HasLadders => Ladders.Count > 0;

    /// <summary>涨停概况文本。</summary>
    public string LadderStatus => !string.IsNullOrWhiteSpace(_ladderError)
        ? _ladderError
        : _limitUp is null || _limitUp.Total == 0
            ? "暂无涨停数据"
            : LadderIsToday
                ? $"{_limitUp.Date} · 涨停 {_limitUp.Total} 家 / 炸板 {_limitUp.FailedTotal} 家"
                : $"今日暂无涨停池数据，显示{LadderDateLabel} · 涨停 {_limitUp.Total} 家 / 炸板 {_limitUp.FailedTotal} 家";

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
    /// <summary>单独刷新涨停池（天梯用），空数据时重试一次。</summary>
    public AsyncRelayCommand RefreshLadderCommand { get; private set; } = null!;

    public async Task RefreshLimitUpAsync(bool manual = false)
    {
        if (_isLimitUpBusy)
        {
            return;
        }

        if (manual)
        {
            _laddersRetryAfter = DateTime.MinValue;
        }

        _isLimitUpBusy = true;
        try
        {
            var source = new EastmoneyLimitUpSource();
            var today = DateOnly.FromDateTime(DateTime.Today);
            LimitUpSnapshot? latest = null;

            // 今日盘前 / 周末 / 节假日涨停池为空：向前找最近一个有数据的交易日作为主表。
            for (var attempt = 0; attempt < 2; attempt++)
            {
                latest = await FindLatestLimitUpAsync(source, today, 14).ConfigureAwait(true);
                if (latest is not null || !string.IsNullOrWhiteSpace(EastmoneyLimitUpSource.LastError))
                {
                    break;
                }

                await Task.Delay(600).ConfigureAwait(true);
            }

            if (latest is null)
            {
                _ladderError = string.IsNullOrWhiteSpace(EastmoneyLimitUpSource.LastError)
                    ? "暂无涨停数据"
                    : "涨停池获取失败（网络或接口不可用），稍后重试";
                _laddersRetryAfter = DateTime.Now + MarketAuxRetryBackoff;
                OnPropertyChanged(nameof(LadderStatus), nameof(LadderCaption));
                return;
            }

            _limitUp = latest;
            _laddersRetryAfter = DateTime.MinValue;
            _prevLimitUp = await FindPreviousLimitUpAsync(source, latest.Date, 14).ConfigureAwait(true);
            _ladderError = string.Empty;
            RebuildLadders();
            OnPropertyChanged(nameof(LadderStatus));
            OnPropertyChanged(nameof(LadderMaxText));
            OnPropertyChanged(nameof(LadderStockText));
            OnPropertyChanged(nameof(LadderGroupText));
            OnPropertyChanged(nameof(MarketLimitUpText));
            OnPropertyChanged(nameof(PrevLadderCaption));
            OnPropertyChanged(nameof(LadderCompareText));
        }
        catch (Exception ex)
        {
            // 由 Render 触发的后台刷新不能把异常抛成未观察任务异常。
            _ladderError = "涨停池获取失败（网络或接口不可用），稍后重试";
            _laddersRetryAfter = DateTime.Now + MarketAuxRetryBackoff;
            AppLog.Error("加载涨停池失败", ex);
            OnPropertyChanged(nameof(LadderStatus), nameof(LadderCaption));
        }
        finally
        {
            _isLimitUpBusy = false;
        }
    }

    /// <summary>从指定日期向前找最近一个非空涨停池（跳过周末；无数据时继续向前，网络错误时停止）。</summary>
    private static async Task<LimitUpSnapshot?> FindLatestLimitUpAsync(EastmoneyLimitUpSource source, DateOnly start, int lookbackDays)
    {
        for (var i = 0; i <= lookbackDays; i++)
        {
            var day = start.AddDays(-i);
            if (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            {
                continue;
            }

            var snapshot = await source.FetchAsync(day).ConfigureAwait(true);
            if (snapshot.Total > 0)
            {
                return snapshot;
            }

            if (!string.IsNullOrWhiteSpace(EastmoneyLimitUpSource.LastError))
            {
                return null;
            }
        }

        return null;
    }

    /// <summary>取主表日前一个交易日的涨停池，用于晋级 / 炸板 / 断板对照。</summary>
    private static async Task<LimitUpSnapshot?> FindPreviousLimitUpAsync(EastmoneyLimitUpSource source, string currentDate, int lookbackDays)
    {
        for (var i = 1; i <= lookbackDays; i++)
        {
            DateOnly day;
            if (DateOnly.TryParseExact(currentDate, "yyyyMMdd", out var parsed))
            {
                day = parsed.AddDays(-i);
            }
            else
            {
                day = DateOnly.FromDateTime(DateTime.Today).AddDays(-i);
            }

            if (day.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday)
            {
                continue;
            }

            var snapshot = await source.FetchAsync(day).ConfigureAwait(true);
            if (snapshot.Total > 0)
            {
                return snapshot;
            }

            if (!string.IsNullOrWhiteSpace(EastmoneyLimitUpSource.LastError))
            {
                return null;
            }
        }

        return null;
    }

    /// <summary>按当前涨停池重建天梯（含昨日对照）。</summary>
    private void RebuildLadders()
    {
        Ladders.Clear();
        PrevLadders.Clear();

        if (_limitUp is null || _limitUp.Total == 0)
        {
            OnPropertyChanged(nameof(HasLadders));
            OnPropertyChanged(nameof(HasPrevLadders));
            OnPropertyChanged(nameof(LadderStatus));
            return;
        }

        var maxBoards = _limitUp.Ladders.FirstOrDefault()?.Stocks.FirstOrDefault()?.Boards ?? 0;

        foreach (var group in _limitUp.Ladders.Take(8))
        {
            var boards = group.Stocks.FirstOrDefault()?.Boards ?? 1;
            Ladders.Add(new LadderRow
            {
                Title = boards <= 1 ? "首板" : boards + "连板",
                LayerTag = boards == maxBoards && boards >= 2 ? "最高标" : boards >= 2 ? "低位标" : "首晋板",
                Stocks = group.Stocks.Take(40).Select(s => new LadderStockRow
                {
                    Name = s.Name,
                    Code = s.Code,
                    SealTime = s.SealTime,
                    Boards = s.Boards,
                    StatCount = s.StatCount,
                    BoardsText = s.TianBoardText,
                    PatternText = s.Pattern,
                    FundText = s.FundText,
                    PriceText = "—",
                }).ToList(),
            });
        }

        BuildPrevLadders();

        OnPropertyChanged(nameof(HasLadders));
        OnPropertyChanged(nameof(HasPrevLadders));
        OnPropertyChanged(nameof(LadderStatus));
        OnPropertyChanged(nameof(PrevLadderCaption));
        OnPropertyChanged(nameof(LadderCompareText));
    }

    /// <summary>
    ///     昨日连板对照：昨日涨停池逐只判断今天的状态
    ///     —— 今天仍在涨停池 = 晋级；在今天炸板池 = 炸板；其余 = 断板。
    /// </summary>
    private void BuildPrevLadders()
    {
        _prevPromoted = 0;
        _prevFailed = 0;
        _prevBroken = 0;
        _prevLadderCount = 0;

        if (_prevLimitUp is not { Total: > 0 } || _limitUp is null)
        {
            return;
        }

        var todayByCode = new Dictionary<string, LimitUpStock>(StringComparer.OrdinalIgnoreCase);
        foreach (var stock in _limitUp.Ladders.SelectMany(g => g.Stocks))
        {
            todayByCode[stock.Code] = stock;
        }

        var todayFailed = new HashSet<string>(
            _limitUp.FailedStocks.Select(s => s.Code),
            StringComparer.OrdinalIgnoreCase);

        var prevMaxBoards = _prevLimitUp.Ladders.FirstOrDefault()?.Stocks.FirstOrDefault()?.Boards ?? 0;

        foreach (var group in _prevLimitUp.Ladders.Take(8))
        {
            var boards = group.Stocks.FirstOrDefault()?.Boards ?? 1;
            if (boards >= 2)
            {
                _prevLadderCount += group.Stocks.Count;
            }

            var rows = group.Stocks.Take(40).Select(s =>
            {
                string status;
                if (todayByCode.ContainsKey(s.Code))
                {
                    status = "晋级";
                }
                else if (todayFailed.Contains(s.Code))
                {
                    status = "炸板";
                }
                else
                {
                    status = "断板";
                }

                if (boards >= 2)
                {
                    if (status == "晋级") _prevPromoted++;
                    else if (status == "炸板") _prevFailed++;
                    else _prevBroken++;
                }

                return new LadderStockRow
                {
                    Name = s.Name,
                    Code = s.Code,
                    SealTime = s.SealTime,
                    Boards = s.Boards,
                    StatCount = s.StatCount,
                    BoardsText = s.TianBoardText,
                    PatternText = s.Pattern,
                    FundText = s.FundText,
                    PriceText = "—",
                    StatusText = status,
                };
            }).ToList();

            PrevLadders.Add(new LadderRow
            {
                Title = boards <= 1 ? "首板" : boards + "连板",
                LayerTag = boards == prevMaxBoards && boards >= 2 ? "最高标" : boards >= 2 ? "低位标" : "首晋板",
                Stocks = rows,
            });
        }
    }
    private async Task RefreshSectorsAsync(bool manual = false)
    {
        if (_isSectorBusy)
        {
            return;
        }

        if (manual)
        {
            _sectorsRetryAfter = DateTime.MinValue;
        }

        _isSectorBusy = true;
        SectorStatus = "正在加载板块行情…";

        try
        {
            var list = await _sectorSource.FetchAsync(9).ConfigureAwait(true);

            if (list.Count == 0)
            {
                var cached = LoadSectorCache();
                if (cached.Count > 0)
                {
                    var maxCached = cached.Max(s => Math.Abs(s.ChangePercent));
                    SyncSectors(cached.OrderByDescending(s => s.ChangePercent)
                        .Select(s => SectorRow.From(s, maxCached))
                        .ToList());
                    SectorStatus = $"{DateTime.Now:HH:mm:ss} · 接口限流，显示上次缓存 · {(EastmoneySectorSource.LastError ?? "无响应")}";
                }
                else
                {
                    SectorStatus = "板块获取失败：" + (EastmoneySectorSource.LastError ?? "接口未返回数据");
                }

                _sectorsRetryAfter = DateTime.Now + MarketAuxRetryBackoff;
                return;
            }

            var max = list.Max(s => Math.Abs(s.ChangePercent));
            SyncSectors(list.OrderByDescending(s => s.ChangePercent)
                .Select(s => SectorRow.From(s, max))
                .ToList());

            SaveSectorCache(list);
            _sectorsRetryAfter = DateTime.MinValue;
            var up = list.Count(s => s.IsUp);
            SectorStatus = $"{DateTime.Now:HH:mm:ss} · 涨 {up} / 跌 {list.Count - up} · 行业板块";
        }
        catch (Exception ex)
        {
            SectorStatus = "板块加载失败：" + ex.Message;
            _sectorsRetryAfter = DateTime.Now + MarketAuxRetryBackoff;
            AppLog.Error("加载板块失败", ex);
        }
        finally
        {
            _isSectorBusy = false;
        }
    }

    /// <summary>原地同步板块列表：数量不变时逐项替换，避免整块清空导致页面高度塌陷、滚动条跳回顶部。</summary>
    private void SyncSectors(IReadOnlyList<SectorRow> rows)
    {
        for (var i = 0; i < rows.Count; i++)
        {
            if (i < Sectors.Count)
            {
                Sectors[i] = rows[i];
            }
            else
            {
                Sectors.Add(rows[i]);
            }
        }

        while (Sectors.Count > rows.Count)
        {
            Sectors.RemoveAt(Sectors.Count - 1);
        }

        TopSectors.Clear();
        foreach (var row in rows.Take(12))
        {
            TopSectors.Add(row);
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
    /// <summary>设置实时行情源优先级（id 列表，靠前的先用）。</summary>
    public void SetRealtimePriority(IReadOnlyList<string> ids) => _realtime.SetPriority(ids);

    /// <summary>开始 / 停止监测。</summary>
    private void ToggleMonitor()
    {
        if (IsMonitoring)
        {
            _monitorStoppedByUser = true;
            _monitorWanted = false;
            _monitorPausedForBackground = false;
            StopMonitor();
        }
        else
        {
            _monitorStoppedByUser = false;
            _monitorPausedForBackground = false;
            StartMonitor();
        }
    }

    private bool _monitorStoppedByUser;

    private bool _monitorPausedForBackground;

    /// <summary>监测意图：为 true 表示监管理应在前台自动运行（后台暂停期间保持 true）。</summary>
    private bool _monitorWanted;

    private bool _appInBackground;

    /// <summary>Android 进入后台：暂停 600ms 轮询但记住「用户原本在监测」，不改变用户意图。</summary>
    public void PauseMonitorForBackground()
    {
        _appInBackground = true;
        if (!IsMonitoring)
        {
            return;
        }

        _monitorTimer.Stop();
        _monitorPausedForBackground = true;
        IsMonitoring = false;
        QuoteStatusText = "应用在后台，已暂停监测";
    }

    /// <summary>Android 回到前台：只恢复因后台而暂停的监测；用户手动停止的不会被偷偷重启。</summary>
    public void ResumeMonitorFromBackground()
    {
        _appInBackground = false;
        if (_monitorStoppedByUser || (!_monitorPausedForBackground && !_monitorWanted))
        {
            _monitorPausedForBackground = false;
            return;
        }

        _monitorPausedForBackground = false;

        RebuildSymbols();
        if (_symbols.Count == 0)
        {
            QuoteStatusText = "已回到前台；当前没有可监测的标的";
            return;
        }

        if (IsMonitoring)
        {
            return;
        }

        BeginTimer();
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
        _monitorStoppedByUser = false;
        _monitorPausedForBackground = false;
        RebuildSymbols();
        if (_symbols.Count == 0)
        {
            StatusText = "还没有持仓、自选或提醒标的，无法开始监测";
            StatusBrush = Palette.Warn;
            return;
        }

        // 先记下用户意图：若随后因网络较慢切到后台，回前台时 Resume 仍能恢复这次启动。
        _monitorWanted = true;

        if (_series.Count == 0 && _holdings.Count > 0)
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
        // 后台中 / 用户已手动停止：任何在途的启动（await 之后）都不能重新打开 600ms 轮询。
        if (_appInBackground || _monitorStoppedByUser)
        {
            return;
        }

        RebuildSymbols();
        if (_symbols.Count == 0)
        {
            StatusText = "持仓代码无法解析，无法监测";
            StatusBrush = Palette.Warn;
            return;
        }

        IsMonitoring = true;
        _monitorWanted = true;
        SessionText = TradingSession.Describe(DateTime.Now);
        QuoteStatusText = "正在获取实时价…";
        _monitorTimer.Interval = TickInterval(_intervalSeconds);
        _monitorTimer.Start();
        // 立即持久化「监测开启」意图，避免只改间隔 / 切后台时把 RealtimeEnabled 写成 false。
        _requestSave();
        _ = RefreshQuoteAsync();
    }

    /// <summary>
    ///     手势滑动期间冻结界面刷新（数据仍照常拉），停手后补一次。
    ///     滚动掉帧的主要来源是每 2 秒一次的全量重排，冻结后滚动只做绘制。
    /// </summary>
    public void SetUserScrolling(bool scrolling)
    {
        if (_uiFrozenForScroll == scrolling)
        {
            return;
        }

        _uiFrozenForScroll = scrolling;
        if (!scrolling && _uiRefreshPending)
        {
            _uiRefreshPending = false;
            _ = RefreshQuoteAsync();
        }
    }
    /// <summary>停止监测并回到收盘价口径。</summary>
    public void StopMonitor()
    {
        _monitorTimer.Stop();
        IsMonitoring = false;
        _monitorWanted = false;
        QuoteStatusText = "已停止监测（显示收盘价）";
        // 立即落盘「用户已停止」，否则马上杀掉应用再打开会在交易时段被自动恢复监测。
        _requestSave();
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
        RebuildSymbols();
        if (_symbols.Count == 0)
        {
            SessionText = TradingSession.Describe(DateTime.Now);
            return;
        }

        if (_series.Count == 0 && _holdings.Count > 0)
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

        // 等待日线 / 实时价期间，用户可能已手动停止或切到后台：此时不能再按旧意图启动。
        if (_monitorStoppedByUser || _appInBackground)
        {
            return;
        }

        _monitorWanted = true;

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
    /// <summary>回到前台时用：还在交易时段且没在监测，就重新拉起来。</summary>
    public void StartMonitorIfConfigured()
    {
        // 用户手动点了「停止监测」后，从后台回来（或切换页面）不能再自动拉起。
        if (_monitorStoppedByUser || _monitorPausedForBackground || _appInBackground)
        {
            return;
        }

        RebuildSymbols();
        if (IsMonitoring || _symbols.Count == 0)
        {
            return;
        }

        if (!TradingSession.IsTradingTime(DateTime.Now))
        {
            return;
        }

        _autoMonitor = true;
        _ = AutoStartAsync();
    }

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
                IsNetworkDown = true;
                return;
            }

            var tickWatch = Stopwatch.StartNew();
            ApplyQuotes(batch);
            tickWatch.Stop();
            if (tickWatch.ElapsedMilliseconds >= 8)
            {
                AppLog.Info($"[性能] 行情刷新 UI 耗时 {tickWatch.ElapsedMilliseconds} ms（{_holdings.Count} 只）");
            }

            IsNetworkDown = false;
            QuoteStatusText = batch.Message is null
                ? $"{batch.SourceName} · {batch.FetchedAt:HH:mm:ss}"
                : $"{batch.SourceName} · {batch.FetchedAt:HH:mm:ss} · {batch.Message}";
        }
        catch (Exception ex)
        {
            AppLog.Error("实时行情刷新失败", ex);
            QuoteStatusText = "行情刷新失败：" + ex.Message;
            IsNetworkDown = true;
        }
        finally
        {
            IsQuoteBusy = false;
        }
    }

    private void ApplyQuotes(RealtimeQuoteBatch batch)
    {
        foreach (var (symbol, quote) in batch.Quotes)
        {
            if (quote is { IsValid: true, Price: > 0 })
            {
                _latestPrices[symbol] = quote.Price;
            }
        }

        ApplyWatchQuotes(batch);

        if (_series.Count == 0)
        {
            var tickNow = DateTime.Now;
            if (tickNow - _lastAlertCheckAt >= TimeSpan.FromSeconds(5))
            {
                _lastAlertCheckAt = tickNow;
                EvaluateAlerts();
            }

            return;
        }

        // 用户正在滑动：只记一笔待刷新，停手后再画，避免刷新打断滚动
        if (_uiFrozenForScroll)
        {
            _uiRefreshPending = true;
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
        UpdateBarCacheText();

        // 净值曲线与提醒求值都是重活：盯盘时每 2 秒重算一次会让滚动掉帧，这里限流
        var now = DateTime.Now;
        if (now - _lastAlertCheckAt >= TimeSpan.FromSeconds(5))
        {
            _lastAlertCheckAt = now;
            EvaluateAlerts();
        }

        if (now - _lastHeavyRefreshAt >= TimeSpan.FromSeconds(15))
        {
            _lastHeavyRefreshAt = now;
            _ = LoadEquityCurveAsync();
            _ = UpdateFactorsAsync();
        }

        SourceText = _realtime.LastSourceName is { Length: > 0 } name ? $"实时 · {name}" : "实时";
        LastUpdatedText = $"{liveCount}/{_holdings.Count} 只实时";
    }

    /// <summary>按持仓、自选与提醒标的重建需要监测的代码列表。</summary>
    private void RebuildSymbols()
    {
        var list = new List<SymbolInfo>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Add(string symbol)
        {
            if (SymbolParser.TryParse(symbol, out var info, out _) && seen.Add(info.TencentId))
            {
                list.Add(info);
            }
        }

        foreach (var input in _holdings)
        {
            Add(input.Symbol);
        }

        foreach (var item in _watchItems)
        {
            Add(item.Symbol);
        }

        foreach (var alert in _alerts)
        {
            Add(alert.Symbol);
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

    /// <summary>详情请求代号：切换标的后，晚回来的旧请求一律丢弃。</summary>
    private int _detailRequestId;

    private int _newsRequestId;

    private bool IsCurrentDetailRequest(int requestId) => requestId == _detailRequestId;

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

        // 每次切换标的递增代号：晚回来的旧 K 线 / 盘口 / 资讯 / 资金流结果直接丢弃。
        var requestId = ++_detailRequestId;
        _detailSymbol = info.TencentId;
        _lastDetailQuote = null;
        _detailSeries = null;
        var holding = _holdings.FirstOrDefault(h =>
            string.Equals(h.Symbol, info.TencentId, StringComparison.OrdinalIgnoreCase));

        DetailTitle = $"{(!string.IsNullOrWhiteSpace(holding?.Name) ? holding!.Name : info.Code)}  {info.Code}";
        DetailStatusText = "正在加载 K 线…";

        // 先更新标题并让上一只标的的资讯请求立即失效，再启动盘口/资讯加载；
        // 否则 B 的 extras 可能在标题仍是 A 时同步跑完，把 A 的关键词资讯挂到 B 的标题下。
        _newsRequestId++;
        NewsList.Clear();
        NewsStatus = "正在加载 " + info.Code + " 的相关文章…";
        _ = RefreshDetailExtrasAsync(info, requestId);

        if (!_series.TryGetValue(info.TencentId, out var series))
        {
            series = await _service.LoadSeriesAsync(info).ConfigureAwait(true);
            if (requestId != _detailRequestId)
            {
                return;
            }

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
        _ = LoadMoneyFlowAsync(info, requestId);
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
        if (_detailSeries is null || _lastDetailQuote is null
            || !string.Equals(_lastDetailQuote.Symbol, _detailSeries.Symbol, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }
        if (_lastDetailQuote.PrevClose > 0 && _detailSeries is not null)
        {
            UpdateLimitUpAnalysis(_detailSeries.Symbol, _detailSeries.Name, _lastDetailQuote.PrevClose, _lastDetailQuote.Price, _detailSeries.Bars);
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
        // 渲染入口统一补齐当日 K 线：无论行情先到还是日线先到，图里都要有今天
        if (_lastDetailQuote is { } todayQuote
            && string.Equals(todayQuote.Symbol, series.Symbol, StringComparison.OrdinalIgnoreCase))
        {
            series = BarMerger.AppendQuoteBarIfMissing(series, todayQuote);
            _detailSeries = series;
        }

        // 异动空间只依赖历史收盘和当前价；即使盘口接口失败，也要用最近收盘价把表先算出来。
        var lastClose = series.Bars.Count > 0 ? series.Bars[^1].Close : 0d;
        var currentPrice = _lastDetailQuote is { } quote
            && string.Equals(quote.Symbol, series.Symbol, StringComparison.OrdinalIgnoreCase)
            && quote.Price > 0
                ? quote.Price
                : lastClose;
        UpdateLimitUpAnalysis(series.Symbol, series.Name, lastClose, currentPrice, series.Bars);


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

    private async Task LoadMoneyFlowAsync(SymbolInfo info, int requestId)
    {
        var series = await _moneyFlow.GetAsync(info, 120).ConfigureAwait(true);

        if (!IsCurrentDetailRequest(requestId))
        {
            return;
        }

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

    /// <summary>载入成交记录（配置加载时调用）。</summary>
    public void ApplyTrades(IReadOnlyList<TradeEntry> trades)
    {
        _trades = trades?.ToList() ?? new List<TradeEntry>();
        RebuildDeals();
    }

    /// <summary>重新结算并刷新成交表格与汇总。</summary>
    /// <summary>载入提醒规则（配置加载时调用）。</summary>
    /// <summary>计算组合净值曲线（按成交记录还原持股 + 日线估值 + 沪深300 对比）。</summary>
    public async Task LoadEquityCurveAsync(bool force = false)
    {
        // 没有成交记录时：按「当前持仓在区间内保持不变」回溯估值，
        // 这样即使只手工录了成本与数量，也能看到净值曲线（只是不含历史调仓）。
        var assumed = false;
        IReadOnlyList<TradeEntry> effectiveTrades = _trades;

        if (_trades.Count == 0)
        {
            var holdingsForCurve = (_snapshot?.Holdings ?? Array.Empty<HoldingMetrics>())
                .Where(h => !h.HasError && h.Shares > 0 && h.Price > 0)
                .ToList();

            if (holdingsForCurve.Count == 0)
            {
                EquityPoints = Array.Empty<NavPoint>();
                EquitySummaryText = "还没有持仓：先添加一只股票（手机点「＋」），就能看到净值曲线。";
                return;
            }

            assumed = true;
            var synthetic = new List<TradeEntry>(holdingsForCurve.Count);
            foreach (var holding in holdingsForCurve)
            {
                synthetic.Add(new TradeEntry
                {
                    Symbol = holding.Symbol,
                    Name = holding.Name,
                    Side = TradeSide.Buy,
                    Price = holding.Cost > 0 ? holding.Cost : holding.Price,
                    Shares = holding.Shares,
                    // 放在很早的日期，保证整段区间都有持仓
                    Date = new DateTime(2000, 1, 1),
                });
            }

            effectiveTrades = synthetic;
        }

        // 5 分钟缓存只对同一组合有效：持仓/成交变化后立即重算，否则增删改后曲线、区间收益、最大回撤会过期。
        var fingerprint = string.Join("|",
            effectiveTrades.Select(t => $"{t.Symbol}:{t.Side}:{t.Price:R}:{t.Shares:R}:{t.Fee:R}:{t.Date:yyyyMMdd}")
                .OrderBy(s => s, StringComparer.Ordinal));
        if (!force && string.Equals(fingerprint, _equityFingerprint, StringComparison.Ordinal)
            && DateTime.Now - _equityLoadedAt < TimeSpan.FromMinutes(5) && HasEquity)
        {
            return;
        }

        var equityRequest = ++_equityRequestId;

        try
        {
            var symbols = effectiveTrades
                .Select(t => t.Symbol)
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            var bars = new Dictionary<string, IReadOnlyList<Bar>>(StringComparer.OrdinalIgnoreCase);
            foreach (var symbol in symbols)
            {
                if (!SymbolParser.TryParse(symbol, out var info, out _))
                {
                    continue;
                }

                if (!_series.TryGetValue(info.TencentId, out var series) || series.Bars.Count < 2)
                {
                    series = await _service.LoadSeriesAsync(info).ConfigureAwait(true);
                }

                if (equityRequest != _equityRequestId)
                {
                    return;
                }

                if (series?.Bars.Count >= 2)
                {
                    bars[info.TencentId] = series.Bars;
                }
            }

            if (bars.Count == 0)
            {
                EquitySummaryText = "取不到日线数据，无法计算净值曲线";
                return;
            }

            IReadOnlyList<Bar>? benchmark = null;
            if (SymbolParser.TryParse("sh000300", out var bench, out _))
            {
                try
                {
                    var benchSeries = await _service.LoadSeriesAsync(bench).ConfigureAwait(true);
                    benchmark = benchSeries?.Bars;
                }
                catch (Exception ex)
                {
                    AppLog.Error("加载基准失败", ex);
                }
            }

            var result = EquityCurve.Compute(effectiveTrades, bars, benchmark);
            if (equityRequest != _equityRequestId)
            {
                return;
            }

            if (result.IsEmpty)
            {
                EquitySummaryText = "成交记录不足，无法计算净值曲线";
                return;
            }

            EquityPoints = result.Points;
            _equityLoadedAt = DateTime.Now;
            _equityFingerprint = fingerprint;

            EquityReturnText = Format.Percent(result.PeriodReturn);
            EquityBenchmarkText = Format.Percent(result.BenchmarkReturn);
            EquityDrawdownText = Format.Percent(result.MaxDrawdown);
            EquityWinRateText = result.WinRate.ToString("P0");
            EquitySummaryText = $"{result.Points[0].Date:yyyy-MM-dd} → {result.Points[^1].Date:yyyy-MM-dd} · "
                + $"{result.Days} 个交易日 · 当前净值 {result.Points[^1].Normalized:0.0000}";
            EquityNoteText = assumed
                ? "无成交记录：按「当前持仓在这段时间内保持不变」回溯估值，未含历史调仓；在「成交记录」页记一笔后即为真实时间加权净值。"
                : $"时间加权净值（含 {Trades.Count} 笔成交记录，买入计流入、卖出计流出）。";

            OnPropertyChanged(nameof(EquityReturnText), nameof(EquityBenchmarkText),
                nameof(EquityDrawdownText), nameof(EquityWinRateText));
        }
        catch (Exception ex)
        {
            AppLog.Error("计算净值曲线失败", ex);
            EquitySummaryText = "计算净值曲线失败：" + ex.Message;
        }
    }

    public void ApplyAlerts(IReadOnlyList<AlertRule> alerts)
    {
        _alerts = alerts?.ToList() ?? new List<AlertRule>();
        RefreshAlertSymbolOptions();
        RebuildAlerts();
        _ = EnsureAlertSeriesAsync();
    }

    /// <summary>刷新提醒表格。</summary>
    public void RebuildAlerts()
    {
        AlertRows.Clear();

        foreach (var rule in _alerts)
        {
            AlertRows.Add(new AlertRow
            {
                Id = rule.Id,
                Symbol = rule.Symbol,
                Name = string.IsNullOrWhiteSpace(rule.Name) ? rule.Symbol : rule.Name,
                KindText = rule.Kind switch
                {
                    AlertKind.PriceAbove => "价格≥",
                    AlertKind.PriceBelow => "价格≤",
                    AlertKind.Deviation => $"偏离 MA{rule.MaPeriod}",
                    _ => "异动线",
                },
                ConditionText = rule.Kind switch
                {
                    AlertKind.PriceAbove or AlertKind.PriceBelow => rule.Threshold.ToString("0.00"),
                    AlertKind.Deviation => $"±{Math.Abs(rule.Threshold):0.00}%",
                    _ => "触及即提醒",
                },
                LastText = rule.LastTriggeredAt is { } at ? at.ToString("MM-dd HH:mm") : "未触发",
                Note = rule.Note,
                Enabled = rule.Enabled,
            });
        }

        var enabled = _alerts.Count(a => a.Enabled);
        AlertStatusText = _alerts.Count == 0
            ? "还没有提醒规则"
            : $"{_alerts.Count} 条规则 · 启用 {enabled} 条 · 监测中每 5 秒检查，手动刷新也会检查";
        OnPropertyChanged(nameof(HasAlertRows));
    }

    /// <summary>用当前行情/均线/异动线求值一次提醒。</summary>
    private void EvaluateAlerts()
    {
        if (_alerts.Count == 0)
        {
            return;
        }

        var quotes = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        var maValues = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        var lines = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);

        // 持仓用重算后的现价与均线；自选 / 提醒专用的标的用最近实时价和本地日线。
        foreach (var holding in (_snapshot?.Holdings ?? Array.Empty<HoldingMetrics>()).Where(h => !h.HasError && h.Price > 0))
        {
            quotes[holding.Symbol] = holding.Price;

            if (holding.MaValue > 1e-9)
            {
                maValues[holding.Symbol] = holding.MaValue;
            }
        }

        foreach (var rule in _alerts.Where(a => a.Enabled && !string.IsNullOrWhiteSpace(a.Symbol)))
        {
            var symbol = rule.Symbol;
            if (!quotes.TryGetValue(symbol, out var price))
            {
                if (!_latestPrices.TryGetValue(symbol, out price) || price <= 0)
                {
                    continue;
                }

                quotes[symbol] = price;
            }

            if (!_series.TryGetValue(symbol, out var series) || series.Bars.Count < 2)
            {
                if (rule.Kind == AlertKind.Deviation)
                {
                    maValues.Remove(symbol);
                }
                continue;
            }

            // 偏离率提醒按规则自己的均线周期计算，不能复用手动设置里的全局 MA。
            if (rule.Kind == AlertKind.Deviation)
            {
                var ma = MovingAverageWithPrice(series.Bars, Math.Max(2, rule.MaPeriod), price);
                if (ma > 1e-9)
                {
                    maValues[symbol] = ma;
                }
                else
                {
                    maValues.Remove(symbol);
                }
            }

            if (rule.Kind == AlertKind.AbnormalLine && !lines.ContainsKey(symbol) && series.Bars.Count >= 11)
            {
                var analysis = AbnormalLineAnalyzer.AnalyzeSpace(series.Bars, price, symbol, 10, series.Bars[^1].Date);
                if (analysis.CurrentRulePrice > 0)
                {
                    lines[symbol] = analysis.CurrentRulePrice;
                }
            }
        }

        var hits = AlertEvaluator.Evaluate(_alerts, quotes, maValues, lines, DateTime.Now);
        if (hits.Count == 0)
        {
            return;
        }

        RebuildAlerts();
        _requestSave();

        var text = hits.Count == 1
            ? hits[0].Message
            : string.Join("　·　", hits.Take(3).Select(h => h.Message));

        ShowToast(text);
        StatusText = "提醒：" + text;
        StatusBrush = Palette.Warn;
    }

    private static double MovingAverageWithPrice(IReadOnlyList<Bar> bars, int period, double price)
    {
        if (bars.Count < period || period <= 0 || price <= 0)
        {
            return 0d;
        }

        var sum = price;
        for (var i = bars.Count - period + 1; i < bars.Count; i++)
        {
            sum += bars[i].Close;
        }

        return sum / period;
    }

    /// <summary>弹出通知气泡（6 秒后自动消失）。</summary>
    public void ShowToast(string text)
    {
        ToastText = text;
        IsToastVisible = true;

        _toastTimer?.Stop();
        _toastTimer?.Dispose();
        _toastTimer = new System.Timers.Timer(6000) { AutoReset = false };
        _toastTimer.Elapsed += (_, _) =>
        {
            Avalonia.Threading.Dispatcher.UIThread.Post(() => IsToastVisible = false);
        };
        _toastTimer.Start();
    }

    /// <summary>保存编辑器中的提醒策略；编辑模式下更新原规则，否则新增。</summary>
    private void SaveAlert()
    {
        if (SelectedAlertSymbol is not { } symbol)
        {
            StatusText = "先在持仓、自选里添加标的，再设置提醒";
            StatusBrush = Palette.Warn;
            return;
        }

        var kind = SelectedAlertKind?.Kind ?? AlertKind.PriceAbove;
        var threshold = (double)(AlertThresholdInput ?? 0m);
        if (kind is AlertKind.PriceAbove or AlertKind.PriceBelow or AlertKind.Deviation && threshold <= 0)
        {
            StatusText = "阈值要大于 0";
            StatusBrush = Palette.Warn;
            return;
        }

        var maPeriod = Math.Clamp((int)(AlertMaInput ?? 20m), 2, 250);
        var note = (AlertNoteInput ?? string.Empty).Trim();
        var rule = IsEditingAlert
            ? _alerts.FirstOrDefault(a => string.Equals(a.Id, _editingAlertId, StringComparison.OrdinalIgnoreCase))
            : null;

        if (rule is null)
        {
            var duplicate = _alerts.FirstOrDefault(a =>
                string.Equals(a.Symbol, symbol.Symbol, StringComparison.OrdinalIgnoreCase)
                && a.Kind == kind
                && Math.Abs(a.Threshold - threshold) < 1e-9
                && (kind != AlertKind.Deviation || a.MaPeriod == maPeriod));
            if (duplicate is not null)
            {
                StatusText = "相同提醒已存在，可直接在列表里编辑";
                StatusBrush = Palette.Warn;
                return;
            }

            rule = new AlertRule
            {
                Symbol = symbol.Symbol,
                Name = symbol.Display,
                Kind = kind,
                Threshold = kind == AlertKind.AbnormalLine ? 0d : threshold,
                MaPeriod = maPeriod,
                Note = note,
            };
            _alerts.Add(rule);
        }
        else
        {
            rule.Symbol = symbol.Symbol;
            rule.Name = symbol.Display;
            rule.Kind = kind;
            rule.Threshold = kind == AlertKind.AbnormalLine ? 0d : threshold;
            rule.MaPeriod = maPeriod;
            rule.Enabled = true;
            rule.Note = note;
            rule.LastTriggeredAt = null;
        }

        var wasEditing = IsEditingAlert;
        _editingAlertId = null;
        RebuildAlerts();
        RefreshAlertSymbolOptions();
        ClearAlertEditor();
        _requestSave();
        RebuildSymbols();
        _ = EnsureAlertSeriesAsync();
        EvaluateAlerts();

        StatusText = wasEditing
            ? $"已保存提醒：{symbol.Display} {SelectedAlertKind?.Label}"
            : $"已添加提醒：{symbol.Display} {SelectedAlertKind?.Label}";
        StatusBrush = Palette.Accent;
    }

    /// <summary>把一条已有提醒载入编辑器。</summary>
    private void BeginEditAlert(AlertRow row)
    {
        var rule = _alerts.FirstOrDefault(a => string.Equals(a.Id, row.Id, StringComparison.OrdinalIgnoreCase));
        if (rule is null)
        {
            return;
        }

        _editingAlertId = rule.Id;
        SelectedAlertSymbol = AlertSymbolOptions.FirstOrDefault(x =>
            string.Equals(x.Symbol, rule.Symbol, StringComparison.OrdinalIgnoreCase));
        SelectedAlertKind = AlertKindOptions.FirstOrDefault(x => x.Kind == rule.Kind) ?? AlertKindOptions[0];
        AlertThresholdInput = (decimal)rule.Threshold;
        AlertMaInput = rule.MaPeriod > 0 ? rule.MaPeriod : 20m;
        AlertNoteInput = rule.Note;
        OnPropertyChanged(nameof(IsEditingAlert), nameof(AlertEditorTitle), nameof(AlertSaveButtonText));
    }

    private void ClearAlertEditor()
    {
        _editingAlertId = null;
        AlertThresholdInput = 0m;
        AlertMaInput = 20m;
        AlertNoteInput = string.Empty;
        OnPropertyChanged(nameof(IsEditingAlert), nameof(AlertEditorTitle), nameof(AlertSaveButtonText));
    }

    /// <summary>刷新提醒编辑器的标的列表：持仓优先，其次自选、已有提醒。</summary>
    public void RefreshAlertSymbolOptions()
    {
        var options = new List<AlertSymbolOption>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void Add(string symbol, string? name)
        {
            if (!SymbolParser.TryParse(symbol, out var info, out _) || !seen.Add(info.TencentId))
            {
                return;
            }

            var label = string.IsNullOrWhiteSpace(name) ? info.Code : name!.Trim();
            var display = label.EndsWith(info.Code, StringComparison.OrdinalIgnoreCase)
                ? label
                : $"{label} {info.Code}";
            options.Add(new AlertSymbolOption(info.TencentId, display));
        }

        foreach (var holding in _holdings)
        {
            Add(holding.Symbol, holding.Name);
        }

        foreach (var item in _watchItems)
        {
            Add(item.Symbol, item.Name);
        }

        foreach (var rule in _alerts)
        {
            Add(rule.Symbol, rule.Name);
        }

        var selectedSymbol = SelectedAlertSymbol?.Symbol;
        AlertSymbolOptions.Clear();
        foreach (var option in options)
        {
            AlertSymbolOptions.Add(option);
        }

        SelectedAlertSymbol = AlertSymbolOptions.FirstOrDefault(x =>
            string.Equals(x.Symbol, selectedSymbol, StringComparison.OrdinalIgnoreCase))
            ?? AlertSymbolOptions.FirstOrDefault();
        OnPropertyChanged(nameof(HasAlertSymbols));
    }

    /// <summary>补取提醒标的的日线，支撑自选 / 非持仓标的的均线与异动线提醒。</summary>
    private async Task EnsureAlertSeriesAsync()
    {
        foreach (var rule in _alerts.ToList())
        {
            if (!SymbolParser.TryParse(rule.Symbol, out var info, out _)
                || _series.ContainsKey(info.TencentId))
            {
                continue;
            }

            try
            {
                var series = await _service.LoadSeriesAsync(info).ConfigureAwait(true);
                if (series is { Bars.Count: >= 2 })
                {
                    _series[info.TencentId] = series;
                }
            }
            catch (Exception ex)
            {
                AppLog.Error("加载提醒标的日线失败", ex);
            }
        }

        EvaluateAlerts();
    }

    /// <summary>删除一条提醒。</summary>
    public void RemoveAlert(AlertRow row)
    {
        _alerts.RemoveAll(a => string.Equals(a.Id, row.Id, StringComparison.OrdinalIgnoreCase));
        if (string.Equals(_editingAlertId, row.Id, StringComparison.OrdinalIgnoreCase))
        {
            ClearAlertEditor();
        }

        RebuildAlerts();
        RefreshAlertSymbolOptions();
        RebuildSymbols();
        _requestSave();
    }

    /// <summary>切换启用状态。</summary>
    public void ToggleAlert(AlertRow row)
    {
        var rule = _alerts.FirstOrDefault(a => string.Equals(a.Id, row.Id, StringComparison.OrdinalIgnoreCase));
        if (rule is null)
        {
            return;
        }

        rule.Enabled = !rule.Enabled;
        RebuildAlerts();
        RebuildSymbols();
        if (rule.Enabled)
        {
            _ = EnsureAlertSeriesAsync();
            EvaluateAlerts();
        }

        _requestSave();
    }

    public void RebuildDeals()
    {
        DealRows.Clear();
        DealStats.Clear();

        var summary = TradeLedger.Settle(_trades);

        // 同一天的多笔成交按用户录入顺序保留（LINQ OrderByDescending 是稳定排序）；
        // 不能按随机 Guid 的 Id 排，否则同日先买后卖会被随机倒序，成本 / 盈亏算错。
        foreach (var trade in _trades.OrderByDescending(t => t.Date))
        {
            DealRows.Add(new DealRow
            {
                Id = trade.Id,
                Symbol = trade.Symbol,
                Name = string.IsNullOrWhiteSpace(trade.Name) ? trade.Symbol : trade.Name,
                DateText = trade.Date.ToString("MM-dd"),
                IsBuy = trade.Side == TradeSide.Buy,
                PriceText = Format.Price(trade.Price),
                SharesText = trade.Shares.ToString("0"),
                AmountText = Format.Money(trade.Amount),
                FeeText = trade.Fee > 0 ? trade.Fee.ToString("0.00") : "—",
                Note = trade.Note,
            });
        }

        foreach (var position in summary.Positions)
        {
            DealStats.Add(new DealStatRow(
                string.IsNullOrWhiteSpace(position.Name) ? position.Symbol : position.Name,
                position.Symbol,
                position.Shares > 0 ? position.Shares.ToString("0") : "已清仓",
                position.Cost > 0 ? position.Cost.ToString("0.000") : "—",
                position.RealizedProfit == 0 ? "—" : SignedMoney(position.RealizedProfit),
                Palette.Tone(position.RealizedProfit)));
        }

        DealSummaryText = summary.Count == 0
            ? "还没有成交记录"
            : $"已实现盈亏 {SignedMoney(summary.RealizedProfit)} · 费用 {summary.Fee:0.00} · "
              + $"胜率 {summary.WinRate:P0} · {summary.Count} 笔";
    }

    /// <summary>删除一条成交记录。</summary>
    public void RemoveDeal(DealRow row)
    {
        _trades.RemoveAll(t => string.Equals(t.Id, row.Id, StringComparison.OrdinalIgnoreCase));
        RebuildDeals();
        _requestSave();
    }

    /// <summary>用成交记录重算持仓（股数与成本），不覆盖没有成交的标的。</summary>
    /// <summary>首次需要时把本地缓存挂到行情服务上（设置目录在构造之后才确定）。</summary>
    private void EnsureBarCache()
    {
        try
        {
            var dir = _settingsDirectory();
            if (string.IsNullOrWhiteSpace(dir))
            {
                return;
            }

            var target = System.IO.Path.Combine(dir, "cache");
            if (_barCache is not null
                && string.Equals(_barCacheDir, target, StringComparison.OrdinalIgnoreCase))
            {
                _service.Market.Cache = _barCache;
                return;
            }

            // 目录变了（例如换了配置目录）→ 关掉旧的，换成新的
            _barCache?.Dispose();
            _barCache = new BarCache(target);
            _barCacheDir = target;
            _service.Market.Cache = _barCache;
        }
        catch (Exception ex)
        {
            AppLog.Error("挂载本地行情缓存失败", ex);
        }
    }

    /// <summary>刷新本地缓存统计文本。</summary>
    private void UpdateBarCacheText()
    {
        try
        {
            var cache = _service.Market.Cache;
            if (cache is not { Enabled: true })
            {
                BarCacheText = "本地缓存：未启用（配置目录不可写）";
                return;
            }

            // 查库有开销，短时间内不重复查
            var now = DateTime.Now;
            if (now - _lastCacheStatsAt < TimeSpan.FromSeconds(60))
            {
                return;
            }

            _lastCacheStatsAt = now;
            BarCacheText = "本地缓存：" + cache.GetStats().Describe();
        }
        catch (Exception ex)
        {
            AppLog.Error("读取缓存统计失败", ex);
        }
    }

    /// <summary>清空本地日线缓存。</summary>
    public void ClearBarCache()
    {
        _service.Market.Cache?.Clear();
        _service.Market.ClearCache();
        UpdateBarCacheText();
        StatusText = "已清空本地日线缓存";
        StatusBrush = Palette.Warn;
    }

    /// <summary>用左侧编辑区快速记一笔成交（方向默认买入）。</summary>
    private void AddDeal()
    {
        if (!SymbolParser.TryParse(EditSymbol, out var info, out var error))
        {
            StatusText = error;
            StatusBrush = Palette.Up;
            return;
        }

        var price = (double)(EditCost ?? 0m);
        var shares = (double)(EditShares ?? 0m);
        if (price <= 0 || shares <= 0)
        {
            StatusText = "记成交需要成本价与数量都大于 0";
            StatusBrush = Palette.Warn;
            return;
        }

        _trades.Add(new TradeEntry
        {
            Symbol = info.TencentId,
            Name = info.Code,
            Side = TradeSide.Buy,
            Price = price,
            Shares = shares,
            Fee = 0,
            Date = DateTime.Today,
        });

        RebuildDeals();
        StatusText = $"已记一笔买入 {info.Code} {shares:0} 股 @ {price:0.000}";
        StatusBrush = Palette.Accent;
        _requestSave();
    }

    public void RebuildHoldingsFromTrades()
    {
        var summary = TradeLedger.Settle(_trades);
        var changed = 0;

        foreach (var position in summary.Positions.Where(p => p.Shares > 0 && p.Cost > 0))
        {
            var existing = _holdings.FirstOrDefault(h =>
                string.Equals(h.Symbol, position.Symbol, StringComparison.OrdinalIgnoreCase));

            if (existing is null)
            {
                _holdings.Add(new HoldingInput
                {
                    Symbol = position.Symbol,
                    Name = position.Name,
                    Cost = Math.Round(position.Cost, 3),
                    Shares = position.Shares,
                });
                changed++;
            }
            else
            {
                existing.Cost = Math.Round(position.Cost, 3);
                existing.Shares = position.Shares;
                changed++;
            }
        }

        StatusText = changed == 0
            ? "成交记录里没有可用的持仓"
            : $"已按成交记录重算 {changed} 只持仓";
        StatusBrush = changed == 0 ? Palette.Warn : Palette.Accent;
        HoldingsChanged?.Invoke(this, EventArgs.Empty);
        _requestSave();
        _ = RefreshAsync();
    }

    private async Task SaveHoldingAsync()
    {
        ClearPendingRemoveHolding();
        if (!SymbolParser.TryParse(EditSymbol, out var info, out var error))
        {
            StatusText = error;
            StatusBrush = Palette.Up;
            return;
        }

        var cost = (double)(EditCost ?? 0m);
        var todayShares = (double)(EditTodayBuyShares ?? 0m);
        var todayPrice = (double)(EditTodayBuyPrice ?? 0m);

        var shares = (double)(EditShares ?? 0m);

        if (cost <= 0 || shares <= 0)
        {
            StatusText = "成本价与数量都必须大于 0";
            StatusBrush = Palette.Up;
            return;
        }

        if (todayShares < 0 || todayShares > shares)
        {
            StatusText = "今日买入股数需在 0 到持仓数量之间";
            StatusBrush = Palette.Up;
            return;
        }

        if (todayShares > 0 && todayPrice <= 0)
        {
            StatusText = "填写了今日买入股数时，今日买入价必须大于 0";
            StatusBrush = Palette.Up;
            return;
        }

        var existing = _holdings.FirstOrDefault(h =>
            string.Equals(h.Symbol, info.TencentId, StringComparison.OrdinalIgnoreCase));

        if (existing is null)
        {
            _holdings.Add(new HoldingInput
            {
                Symbol = info.TencentId,
                Cost = cost,
                Shares = shares,
                TodayBuyShares = todayShares,
                TodayBuyPrice = todayPrice,
            });
            StatusText = $"已添加 {info.Code}";
        }
        else
        {
            existing.Cost = cost;
            existing.Shares = shares;
            // 编辑已有持仓时也必须保存「今日买入」两个字段：LoadForEdit 会把它们载入编辑区，
            // 用户改完点保存若丢掉会导致今日盈亏按昨收计算错误。
            existing.TodayBuyShares = todayShares;
            existing.TodayBuyPrice = todayPrice;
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
        // 重新点击「删除」时以编辑区当前标的为准：先取消上一次待确认，避免确认面板仍指向旧标的。
        ClearPendingRemoveHolding();

        if (!SymbolParser.TryParse(EditSymbol, out var info, out _))
        {
            StatusText = "请先填写要删除的标的代码";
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

        // 删除不可撤销：先进入待确认状态，用户在编辑区下方再点一次「确认删除」才真正移除。
        _pendingRemoveSymbol = existing.Symbol;
        OnPropertyChanged(nameof(HasPendingRemoveHolding), nameof(PendingRemoveHoldingText));
    }

    private string? _pendingRemoveSymbol;

    /// <summary>是否正在等待用户确认删除持仓。</summary>
    public bool HasPendingRemoveHolding => _pendingRemoveSymbol is not null;

    /// <summary>删除确认提示（含代码与名称）。</summary>
    public string PendingRemoveHoldingText
    {
        get
        {
            if (_pendingRemoveSymbol is null)
            {
                return string.Empty;
            }

            var holding = _holdings.FirstOrDefault(h =>
                string.Equals(h.Symbol, _pendingRemoveSymbol, StringComparison.OrdinalIgnoreCase));
            return holding is null
                ? string.Empty
                : $"确认删除 {holding.Name} {holding.Symbol}？删除后无法撤销，历史成交记录不受影响。";
        }
    }

    private void ConfirmRemoveHolding()
    {
        var pending = _pendingRemoveSymbol;
        if (pending is null)
        {
            return;
        }

        ClearPendingRemoveHolding();
        var existing = _holdings.FirstOrDefault(h =>
            string.Equals(h.Symbol, pending, StringComparison.OrdinalIgnoreCase));
        if (existing is null)
        {
            StatusText = "该持仓已不存在";
            StatusBrush = Palette.Warn;
            return;
        }

        var code = SymbolParser.TryParse(existing.Symbol, out var info, out _) ? info.Code : existing.Symbol;
        _holdings.Remove(existing);
        EditSymbol = string.Empty;
        StatusText = $"已删除 {code}";
        StatusBrush = Palette.Secondary;
        UpdateEditHint();
        HoldingsChanged?.Invoke(this, EventArgs.Empty);
        _requestSave();
        if (_holdings.Count == 0)
        {
            ShowEmptyPortfolioState();
        }
        else
        {
            _ = RefreshAsync();
        }
    }

    private void ClearPendingRemoveHolding()
    {
        if (_pendingRemoveSymbol is null)
        {
            return;
        }

        _pendingRemoveSymbol = null;
        OnPropertyChanged(nameof(HasPendingRemoveHolding), nameof(PendingRemoveHoldingText));
    }

    /// <summary>点击表格行时把该标的载入编辑区。</summary>
    public void LoadForEdit(HoldingRow row)
    {
        // 换行编辑后，上一条「确认删除」的面板必须关闭，否则按钮会删掉旧标的。
        ClearPendingRemoveHolding();
        EditSymbol = row.Symbol;
        // 配置里若混入超大 / NaN / Infinity 数值，直接强转 decimal 会抛 OverflowException 让整页操作失败。
        EditCost = ToEditorDecimal(row.Cost);
        EditShares = ToEditorDecimal(row.Shares);


        var input = _holdings.FirstOrDefault(h =>
            string.Equals(h.Symbol, row.Symbol, StringComparison.OrdinalIgnoreCase));
        EditTodayBuyShares = ToEditorDecimal(input?.TodayBuyShares ?? 0d);
        EditTodayBuyPrice = ToEditorDecimal(input?.TodayBuyPrice ?? 0d);
        foreach (var item in Rows)
        {
            item.IsSelected = ReferenceEquals(item, row);
            item.RowBrush = ReferenceEquals(item, row) ? Palette.AccentSoft : Brushes.Transparent;
        }

        _ = LoadDetailAsync(row.Symbol);
    }

    private static decimal ToEditorDecimal(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            return 0m;
        }

        if (value >= (double)decimal.MaxValue)
        {
            return decimal.MaxValue;
        }

        if (value <= (double)decimal.MinValue)
        {
            return decimal.MinValue;
        }

        return (decimal)value;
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
        Stats.Add(new StatItem { Label = "今日盈亏", Value = "—", Sub = "较上一交易日收盘（今日买入按买入价）", AccentBrush = Palette.Warn });
        Stats.Add(new StatItem { Label = "本月盈亏", Value = "—", Sub = "较上月最后收盘", AccentBrush = Palette.Violet });
        Stats.Add(new StatItem { Label = "涨跌分布", Value = "—", Sub = "按当日涨跌统计", AccentBrush = Palette.Accent });
    }
}
