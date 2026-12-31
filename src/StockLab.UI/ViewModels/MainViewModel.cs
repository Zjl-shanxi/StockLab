// ********************************************
//  ClassName：       MainViewModel.cs
//  CreateTime：      2026-11-30  17:46
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  18:05
//  UpdateAuthor：    DeepSeek
// ********************************************

using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using StockLab.Core.Data;
using StockLab.Core.Models;
using StockLab.Core.Services;
using StockLab.Core.Storage;
using StockLab.UI.Common;
using StockLab.UI.Controls;

namespace StockLab.UI.ViewModels;

/// <summary>主界面的两个页面。</summary>
public enum AppPage
{
    /// <summary>持仓总览（默认）。</summary>
    Portfolio = 0,

    /// <summary>回测分析。</summary>
    Backtest = 1,

    /// <summary>设置（快捷键 / 数据源优先级 / 外观）。</summary>
    Settings = 2,

    /// <summary>连板天梯（放大页）。</summary>
    Ladder = 3,

    /// <summary>板块强度分析（概念 / 行业近 3 个月趋势）。</summary>
    Sector = 4,
}

/// <summary>
/// 主界面视图模型：维护回测参数、执行回测，并把结果整理成 KPI、指标表、成交明细与三张图表。
/// </summary>
public class MainViewModel : ViewModelBase
{
    private readonly MarketDataService _market = new();

    private readonly BacktestService _service;

    /// <summary>多标的对比时保留每只标的的完整结果，供点击行查看明细。</summary>
    private readonly Dictionary<string, BacktestOutcome> _detailCache = new(StringComparer.OrdinalIgnoreCase);

    private SettingsStore? _settingsStore;

    private IStorageProvider? _storageProvider;

    private BarSeries? _customBars;

    private string _symbolText = "510500";

    private string _symbolHint = "支持 600519 / sh600519 / 510500，自动识别沪、深、北交易所";

    private string _startDateText = DateTime.Today.AddYears(-1).ToString("yyyy-MM-dd");

    private string _endDateText = DateTime.Today.ToString("yyyy-MM-dd");

    private decimal? _maPeriodValue = 20m;

    private decimal? _buyDeviationValue = -4m;

    private decimal? _sellDeviationValue = 5m;

    private decimal? _initialCapitalValue = 100000m;

    private decimal? _commissionPercentValue = 0.05m;

    private decimal? _stampDutyPercentValue = 0m;

    private IndexOption _selectedIndex = IndexCatalog.All[0];

    private PositionOption _selectedPosition;

    private SourceOption _selectedSource;

    private bool _isBusy;

    private string _runButtonText = "开始回测";

    private string _statusText = "就绪 · 配置参数后开始回测";

    private IBrush _statusBrush = Palette.Secondary;

    private string _sourceBadge = "未加载";

    private IBrush _sourceBadgeBrush = Palette.Muted;

    private string _noticeText = string.Empty;

    private bool _hasNotice;

    private string _resultTitle = "尚未运行回测";

    private string _resultCode = string.Empty;

    private string _resultSubtitle = "在左侧设置标的、区间与偏离率阈值，然后点击「开始回测」";

    private string _lastUpdatedText = string.Empty;

    private bool _hasTrades;

    private string _tradeCountText = "共 0 笔";

    private bool _isSidebarOpen;

    private ChartModel _deviationChart = new() { EmptyText = "运行回测后显示偏离率走势" };

    private ChartModel _priceChart = new() { EmptyText = "运行回测后显示 K 线与均线" };

    private ChartModel _equityChart = new() { EmptyText = "运行回测后显示策略与基准净值" };

    private ObservableCollection<LegendItem> _priceLegend = new();

    private string _newSymbolText = string.Empty;

    private bool _hasWatchlist;

    private string _watchlistCountText = "0 只";

    private string _compareButtonText = "回测选中标的";

    private bool _hasCompare;

    private bool _isCompareRunning;

    private double _compareProgress;

    private string _compareProgressText = string.Empty;

    private string _compareSummaryText = string.Empty;

    private string _settingsHint = string.Empty;

    private string? _settingsLoadError;

    private AppSettings? _pendingImportSettings;
    private string _pendingImportName = string.Empty;

    /// <summary>已选好并校验通过、等待用户再次确认覆盖的导入配置。</summary>
    public bool HasPendingImport => _pendingImportSettings is not null;

    public string PendingImportText => _pendingImportSettings is null
        ? string.Empty
        : $"已选择 {_pendingImportName}。确认后会用该文件覆盖当前全部配置（原配置保留为 settings.json.bak）；取消则不修改任何内容。";

    /// <summary>全局单例，与参考项目保持一致的静态入口。</summary>
    public static MainViewModel Instance { get; } = new();

    /// <summary>是否桌面外壳：只有桌面才显示最小化 / 最大化 / 关闭按钮。</summary>
    public bool IsDesktopShell =>
        Avalonia.Application.Current?.ApplicationLifetime
            is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime;
    public MainViewModel()
    {
        _service = new BacktestService(_market);

        Indexes = new ObservableCollection<IndexOption>(IndexCatalog.All);
        _selectedIndex = Indexes.FirstOrDefault(x => x.Code == IndexCatalog.DefaultCode) ?? Indexes[0];

        PositionOptions = new ObservableCollection<PositionOption>
        {
            new("满仓", 1d),
            new("半仓", 0.5d),
        };
        _selectedPosition = PositionOptions[0];

        SourceOptions = BuildSourceOptions();
        _selectedSource = SourceOptions[0];

        RunCommand = new AsyncRelayCommand(_ => RunAsync(), _ => !IsBusy && !IsCompareRunning);
        ResetCommand = new RelayCommand(_ => ResetParameters());
        ImportCsvCommand = new AsyncRelayCommand(_ => ImportCsvAsync());
        ToggleSidebarCommand = new RelayCommand(_ => IsSidebarOpen = !IsSidebarOpen);

        ShowPortfolioCommand = new RelayCommand(_ => SetPage(AppPage.Portfolio));
        ShowBacktestCommand = new RelayCommand(_ => SetPage(AppPage.Backtest));
        ShowSettingsCommand = new RelayCommand(_ => SetPage(AppPage.Settings));
        ShowLadderCommand = new RelayCommand(_ =>
        {
            SetPage(AppPage.Ladder);
            _ = Portfolio.RefreshLimitUpAsync();
        });
        ShowSectorCommand = new RelayCommand(_ => SetPage(AppPage.Sector));
        ToggleThemeCommand = new RelayCommand(_ => ToggleTheme());
        Settings = new SettingsViewModel(
            () => new AppSettings
            {
                Theme = _themeMode,
                HotkeyToggleFloat = _hotkeyToggleFloat,
                RealtimePriority = _realtimePriority,
                DailyPriority = _dailyPriority,
                ShowHelpHints = _showHelpHints,
            },
            () =>
            {
                _themeMode = ThemeManager.Mode;
                _hotkeyToggleFloat = Settings.HotkeyText;
                _realtimePriority = Settings.RealtimePriority.Select(p => p.Id).ToList();
                _dailyPriority = Settings.DailyPriority.Select(p => p.Id).ToList();
                _showHelpHints = Settings.ShowHelpHints;
                Portfolio.ShowHelpHints = _showHelpHints;
                SaveSettings();
            },
            ids => Portfolio.SetRealtimePriority(ids));

        Sector = new SectorAnalysisViewModel();
        Portfolio = new PortfolioViewModel(() => SelectedSource, RequestSave, () => SettingsDirectory, _market);
        Portfolio.HoldingsChanged += (_, _) => SyncWatchlistFromHoldings(dropLegacyDefaults: false);
        // 顶栏 / 持仓页切换主题或系统深浅色变化时，同步设置页的选中态与文案。
        ThemeManager.ThemeChanged += (_, _) =>
        {
            Settings.NotifyThemeChanged();
            OnPropertyChanged(nameof(ThemeButtonText));
        };

        AddSymbolCommand = new RelayCommand(_ => AddSymbol());
        RemoveSymbolCommand = new RelayCommand(parameter => RemoveSymbol(parameter as WatchlistItem));
        RunCompareCommand = new AsyncRelayCommand(_ => RunCompareAsync(), _ => !IsCompareRunning && !IsBusy);
        ClearCompareCommand = new RelayCommand(_ => ClearCompare());

        Watchlist = new ObservableCollection<WatchlistItem>();
        CompareRows = new ObservableCollection<CompareRow>();

        Stats = new ObservableCollection<StatItem>();
        MetricGroups = new ObservableCollection<MetricGroup>();
        Trades = new ObservableCollection<TradeRow>();
        DeviationLegend = new ObservableCollection<LegendItem>
        {
            new() { Name = "偏离率", Brush = Palette.Accent },
            new() { Name = "买入阈值", Brush = Palette.Down },
            new() { Name = "卖出阈值", Brush = Palette.Up },
        };
        EquityLegend = new ObservableCollection<LegendItem>
        {
            new() { Name = "策略净值", Brush = Palette.Accent },
            new() { Name = "基准指数", Brush = Palette.Violet },
            new() { Name = "个股持有", Brush = Palette.Muted },
        };
        _priceLegend = new ObservableCollection<LegendItem>
        {
            new() { Name = "收盘价", Brush = Palette.Text },
            new() { Name = "均线 MA20", Brush = Palette.Warn },
            new() { Name = "买入点", Brush = Palette.Up },
            new() { Name = "卖出点", Brush = Palette.Down },
        };

        ResetResultPlaceholders();
    }

    // ==================== 命令 ====================

    /// <summary>执行回测。</summary>
    public AsyncRelayCommand RunCommand { get; }

    /// <summary>恢复默认参数。</summary>
    public RelayCommand ResetCommand { get; }

    /// <summary>导入本地 CSV 行情。</summary>
    public AsyncRelayCommand ImportCsvCommand { get; }

    /// <summary>窄屏下切换参数抽屉。</summary>
    public RelayCommand ToggleSidebarCommand { get; }

    /// <summary>把输入框中的代码加入自选股。</summary>
    public RelayCommand AddSymbolCommand { get; }

    /// <summary>从自选股移除一只标的。</summary>
    public RelayCommand RemoveSymbolCommand { get; }

    /// <summary>对勾选的自选股批量回测并生成对比表。</summary>
    public AsyncRelayCommand RunCompareCommand { get; }

    /// <summary>清空对比结果。</summary>
    public RelayCommand ClearCompareCommand { get; }

    /// <summary>切换到「持仓总览」页。</summary>
    public RelayCommand ShowPortfolioCommand { get; }

    /// <summary>切换到「回测分析」页。</summary>
    public RelayCommand ShowBacktestCommand { get; }

    /// <summary>切换到「设置」页。</summary>
    public RelayCommand ShowSettingsCommand { get; }

    /// <summary>切换到「连板天梯」页。</summary>
    public RelayCommand ShowLadderCommand { get; }

    /// <summary>板块强度分析页命令。</summary>
    public RelayCommand ShowSectorCommand { get; }

    /// <summary>板块分析页视图模型（首次打开时按需加载）。</summary>
    public SectorAnalysisViewModel Sector { get; }

    /// <summary>切换白天 / 黑夜主题。</summary>
    public RelayCommand ToggleThemeCommand { get; }

    /// <summary>顶栏显示的构建标识（确认是否跑的是最新编译）。</summary>
    public string BuildStampText => "持仓统筹 · 量化回测 · 连板天梯";

    /// <summary>主题按钮文案。</summary>
    public string ThemeButtonText => ThemeManager.IsDark ? "☀ 白天" : "🌙 黑夜";

    private void ToggleTheme()
    {
        var next = ThemeManager.IsDark ? ThemeManager.Light : ThemeManager.Dark;
        Settings.SetTheme(next);
        OnPropertyChanged(nameof(ThemeButtonText));
        StatusText = next == ThemeManager.Light ? "已切换到白天主题" : "已切换到黑夜主题";
        StatusBrush = Palette.Secondary;
    }

    /// <summary>持仓看板视图模型。</summary>
    public PortfolioViewModel Portfolio { get; }

    /// <summary>当前页：持仓总览 / 回测分析。</summary>
    /// <summary>当前是否设置页。</summary>
    public bool IsSettingsPage => _activePage == AppPage.Settings;

    /// <summary>设置页视图模型。</summary>
    public SettingsViewModel Settings { get; }

    /// <summary>热键（持久化）。</summary>
    private string _hotkeyToggleFloat = "Ctrl+Alt+F";

    private List<string> _realtimePriority = new();

    // 主题模式的原始配置值（system / dark / light）。ThemeManager.Current 是解析后的深浅色，
    // 用原始值才能让设置页的「跟随系统」保持选中。
    private string _themeMode = ThemeManager.System;

    private bool _showHelpHints = true;

    private List<string> _dailyPriority = new();

    public bool IsPortfolioPage => _activePage == AppPage.Portfolio;

    public bool IsBacktestPage => _activePage == AppPage.Backtest;

    /// <summary>天梯页是否可见。</summary>


    private bool _isMobileLayout;

    /// <summary>手机竖屏布局（宽度小于阈值时由视图设置）。</summary>
    public bool IsMobileLayout
    {
        get => _isMobileLayout;
        set
        {
            if (SetProperty(ref _isMobileLayout, value))
            {
                OnPropertyChanged(nameof(IsDesktopLayout), nameof(IsMobilePortfolio), nameof(IsDesktopPortfolio),
            nameof(IsMobileLadder), nameof(IsDesktopLadder));
            }
        }
    }

    /// <summary>桌面布局（默认）。</summary>
    public bool IsDesktopLayout => !_isMobileLayout;

    /// <summary>移动端持仓页。</summary>
    public bool IsMobilePortfolio => _isMobileLayout && _activePage == AppPage.Portfolio;

    /// <summary>桌面端持仓页。</summary>
    public bool IsDesktopPortfolio => !_isMobileLayout && _activePage == AppPage.Portfolio;

    /// <summary>移动端连板天梯页。</summary>
    public bool IsMobileLadder => _isMobileLayout && _activePage == AppPage.Ladder;

    /// <summary>桌面端连板天梯页。</summary>
    public bool IsDesktopLadder => !_isMobileLayout && _activePage == AppPage.Ladder;

    public bool IsLadderPage => _activePage == AppPage.Ladder;

    public bool IsSectorPage => _activePage == AppPage.Sector;

    /// <summary>回测页是否已有结果。</summary>
    public bool HasResult => !string.IsNullOrEmpty(ResultCode);

    private AppPage _activePage = AppPage.Portfolio;

    /// <summary>LuminaUI 侧边导航的选中键（与当前页面双向同步）。</summary>
    public string NavigationKey
    {
        get => _activePage switch
        {
            AppPage.Backtest => "backtest",
            AppPage.Ladder => "ladder",
            AppPage.Sector => "sector",
            AppPage.Settings => "settings",
            _ => "portfolio",
        };
        set
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return;
            }

            switch (value.Trim().ToLowerInvariant())
            {
                case "backtest":
                    SetPage(AppPage.Backtest);
                    break;
                case "ladder":
                    if (IsLadderPage)
                    {
                        _ = Portfolio.RefreshLimitUpAsync();
                    }
                    else
                    {
                        ShowLadderCommand.Execute(null);
                    }
                    break;
                case "sector":
                    SetPage(AppPage.Sector);
                    break;
                case "settings":
                    SetPage(AppPage.Settings);
                    break;
                default:
                    SetPage(AppPage.Portfolio);
                    break;
            }
        }
    }

    /// <summary>当前页标题（LuminaShell 顶部标题区）。</summary>
    public string PageTitle => _activePage switch
    {
        AppPage.Backtest => "回测分析",
        AppPage.Ladder => "连板天梯",
        AppPage.Sector => "板块分析",
        AppPage.Settings => "设置",
        _ => "持仓总览",
    };

    /// <summary>当前页副标题（LuminaShell 顶部标题区）。</summary>
    public string PageSubtitle => _activePage switch
    {
        AppPage.Backtest => "偏离率与均线策略研究",
        AppPage.Ladder => "涨停复盘 · 连板梯队 · 昨日对照",
        AppPage.Sector => "概念与行业板块 · 近 3 个月趋势 · 强度评分 · 领涨龙头",
        AppPage.Settings => "行情源、外观与数据管理",
        _ => "持仓、盈亏与盘中监测",
    };

    private void SetPage(AppPage page)
    {
        if (_activePage == page)
        {
            return;
        }

        _activePage = page;
        OnPropertyChanged(nameof(IsPortfolioPage), nameof(IsBacktestPage), nameof(IsSettingsPage), nameof(IsLadderPage), nameof(IsSectorPage),
            nameof(NavigationKey), nameof(PageTitle), nameof(PageSubtitle),
            nameof(IsMobilePortfolio), nameof(IsDesktopPortfolio),
            nameof(IsMobileLadder), nameof(IsDesktopLadder));

        if (page == AppPage.Sector)
        {
            _ = Sector.EnsureLoadedAsync();
        }

        if (page == AppPage.Backtest && !HasResult)
        {
            _ = RunAsync();
        }
    }

    /// <summary>供持仓看板调用：把当前全部配置落盘。</summary>
    public void RequestSave() => SaveSettings();

    // ==================== 参数 ====================

    /// <summary>标的代码输入框。</summary>
    public string SymbolText
    {
        get => _symbolText;
        set => SetProperty(ref _symbolText, value);
    }

    /// <summary>输入提示。</summary>
    public string SymbolHint
    {
        get => _symbolHint;
        set => SetProperty(ref _symbolHint, value);
    }

    /// <summary>起始日期文本（yyyy-MM-dd）。</summary>
    public string StartDateText
    {
        get => _startDateText;
        set => SetProperty(ref _startDateText, value);
    }

    /// <summary>截止日期文本（yyyy-MM-dd）。</summary>
    public string EndDateText
    {
        get => _endDateText;
        set => SetProperty(ref _endDateText, value);
    }

    public decimal? MaPeriodValue
    {
        get => _maPeriodValue;
        set => SetProperty(ref _maPeriodValue, value);
    }

    public decimal? BuyDeviationValue
    {
        get => _buyDeviationValue;
        set => SetProperty(ref _buyDeviationValue, value);
    }

    public decimal? SellDeviationValue
    {
        get => _sellDeviationValue;
        set => SetProperty(ref _sellDeviationValue, value);
    }

    public decimal? InitialCapitalValue
    {
        get => _initialCapitalValue;
        set => SetProperty(ref _initialCapitalValue, value);
    }

    public decimal? CommissionPercentValue
    {
        get => _commissionPercentValue;
        set => SetProperty(ref _commissionPercentValue, value);
    }

    public decimal? StampDutyPercentValue
    {
        get => _stampDutyPercentValue;
        set => SetProperty(ref _stampDutyPercentValue, value);
    }

    public ObservableCollection<IndexOption> Indexes { get; }

    public IndexOption SelectedIndex
    {
        get => _selectedIndex;
        set => SetProperty(ref _selectedIndex, value);
    }

    public ObservableCollection<PositionOption> PositionOptions { get; }

    public PositionOption SelectedPosition
    {
        get => _selectedPosition;
        set => SetProperty(ref _selectedPosition, value);
    }

    public ObservableCollection<SourceOption> SourceOptions { get; }

    public SourceOption SelectedSource
    {
        get => _selectedSource;
        set
        {
            if (SetProperty(ref _selectedSource, value))
            {
                OnPropertyChanged(nameof(SelectedSourceNote));
            }
        }
    }

    /// <summary>当前数据平台的接入说明。</summary>
    public string SelectedSourceNote => _selectedSource?.Note ?? string.Empty;

    // ==================== 状态 ====================

    public bool IsBusy
    {
        get => _isBusy;
        set
        {
            if (SetProperty(ref _isBusy, value))
            {
                RunCommand.RaiseCanExecuteChanged();
                RunCompareCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public string RunButtonText
    {
        get => _runButtonText;
        set => SetProperty(ref _runButtonText, value);
    }

    public string StatusText
    {
        get => _statusText;
        set => SetProperty(ref _statusText, value);
    }

    public IBrush StatusBrush
    {
        get => _statusBrush;
        set => SetProperty(ref _statusBrush, value);
    }

    /// <summary>数据源徽章文案，如「腾讯财经」「离线演示数据」。</summary>
    public string SourceBadge
    {
        get => _sourceBadge;
        set => SetProperty(ref _sourceBadge, value);
    }

    public IBrush SourceBadgeBrush
    {
        get => _sourceBadgeBrush;
        set => SetProperty(ref _sourceBadgeBrush, value);
    }

    /// <summary>降级/提示信息。</summary>
    public string NoticeText
    {
        get => _noticeText;
        set => SetProperty(ref _noticeText, value);
    }

    public bool HasNotice
    {
        get => _hasNotice;
        set => SetProperty(ref _hasNotice, value);
    }

    public string ResultTitle
    {
        get => _resultTitle;
        set => SetProperty(ref _resultTitle, value);
    }

    public string ResultCode
    {
        get => _resultCode;
        set => SetProperty(ref _resultCode, value);
    }

    public string ResultSubtitle
    {
        get => _resultSubtitle;
        set => SetProperty(ref _resultSubtitle, value);
    }

    public string LastUpdatedText
    {
        get => _lastUpdatedText;
        set => SetProperty(ref _lastUpdatedText, value);
    }

    public bool IsSidebarOpen
    {
        get => _isSidebarOpen;
        set => SetProperty(ref _isSidebarOpen, value);
    }

    // ==================== 结果 ====================

    public ObservableCollection<StatItem> Stats { get; }

    public ObservableCollection<MetricGroup> MetricGroups { get; }

    public ObservableCollection<TradeRow> Trades { get; }

    public bool HasTrades
    {
        get => _hasTrades;
        set => SetProperty(ref _hasTrades, value);
    }

    public string TradeCountText
    {
        get => _tradeCountText;
        set => SetProperty(ref _tradeCountText, value);
    }

    public ChartModel DeviationChart
    {
        get => _deviationChart;
        set => SetProperty(ref _deviationChart, value);
    }

    public ChartModel PriceChart
    {
        get => _priceChart;
        set => SetProperty(ref _priceChart, value);
    }

    public ChartModel EquityChart
    {
        get => _equityChart;
        set => SetProperty(ref _equityChart, value);
    }

    public ObservableCollection<LegendItem> DeviationLegend { get; }

    public ObservableCollection<LegendItem> PriceLegend
    {
        get => _priceLegend;
        set => SetProperty(ref _priceLegend, value);
    }

    public ObservableCollection<LegendItem> EquityLegend { get; }

    // ==================== 生命周期 ====================

    /// <summary>导出配置文件到用户选择的位置（手机可存到「下载」/微信文件传输助手）。</summary>
    public async Task<string> ExportSettingsAsync()
    {
        if (_storageProvider is null)
        {
            return "当前平台不支持导出";
        }

        var location = StockLab.Core.Storage.SettingsLocator.Resolve();
        var source = location.FilePath;
        if (source is null || !File.Exists(source))
        {
            return "还没有可导出的配置";
        }

        try
        {
            var file = await _storageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "导出配置",
                SuggestedFileName = $"JaSeq-settings-{DateTime.Now:yyyyMMdd-HHmm}.json",
                FileTypeChoices = new[] { new FilePickerFileType("JSON") { Patterns = new[] { "*.json" } } },
            });

            if (file is null)
            {
                return "已取消";
            }

            await using var target = await file.OpenWriteAsync();
            await using var src = File.OpenRead(source);
            await src.CopyToAsync(target);
            return "已导出：" + file.Name;
        }
        catch (Exception ex)
        {
            Common.AppLog.Error("导出配置失败", ex);
            return "导出失败：" + ex.Message;
        }
    }

    /// <summary>选择并校验配置文件；此时不修改当前配置，等待用户在设置页点击「确认覆盖」。</summary>
    public async Task<string> ImportSettingsAsync()
    {
        if (_storageProvider is null)
        {
            return "当前平台不支持导入";
        }

        try
        {
            var files = await _storageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "导入配置",
                AllowMultiple = false,
                FileTypeFilter = new[] { new FilePickerFileType("JSON") { Patterns = new[] { "*.json" } } },
            });

            if (files.Count == 0)
            {
                return "已取消";
            }

            await using var src = await files[0].OpenReadAsync();
            using var reader = new StreamReader(src, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var builder = new StringBuilder();
            var buffer = new char[8192];
            var totalChars = 0;
            while (true)
            {
                var read = await reader.ReadAsync(buffer.AsMemory());
                if (read <= 0) break;
                totalChars += read;
                if (totalChars > MaxImportChars)
                {
                    return $"导入失败：配置文件过大（最多 {MaxImportChars / 1024 / 1024} MB）";
                }

                builder.Append(buffer, 0, read);
            }

            var json = builder.ToString();
            if (!TryValidateImportJson(json, out var reason))
            {
                return "导入失败：" + reason;
            }

            // 与导出 / settings.json 保持同一个 camelCase 源生成上下文；默认反射反序列化区分大小写，
            // 会静默读成空配置（曾导致「导入自己的备份』清空持仓）。同时避免 Android AOT 裁剪风险。
            var restored = JsonSerializer.Deserialize(json, AppSettingsJsonContext.Default.AppSettings);
            if (restored is null)
            {
                return "导入失败：文件内容无法识别";
            }

            if (!NormalizeImportedSettings(restored, out reason))
            {
                return "导入失败：" + reason;
            }

            _pendingImportSettings = restored;
            _pendingImportName = files[0].Name;
            Settings.NotifyImportPendingChanged();
            Common.AppLog.Info($"已预检待导入的配置：{_pendingImportName}（尚未覆盖当前配置）");
            return $"已选择 {files[0].Name}：请确认是否覆盖当前配置（原配置将保留为 settings.json.bak）";
        }
        catch (Exception ex)
        {
            Common.AppLog.Error("读取导入配置失败", ex);
            return "导入失败：" + ex.Message;
        }
    }

    /// <summary>用户在设置页再次确认后，原子写入配置并应用；旧配置自动保留为 settings.json.bak。</summary>
    public async Task<string> ConfirmImportSettingsAsync()
    {
        var pending = _pendingImportSettings;
        var name = _pendingImportName;
        if (pending is null)
        {
            return "没有待确认的导入配置";
        }

        if (_settingsStore is null)
        {
            return "导入失败：配置尚未初始化";
        }

        // 先在内存应用成功，再写盘；任何一步失败都回滚到导入前的配置，不能“报导入失败但磁盘已变”。
        var before = _settingsStore.Load();
        try
        {
            ApplySettings(pending);
        }
        catch (Exception ex)
        {
            Common.AppLog.Error("应用导入配置失败，已回滚当前配置", ex);
            TryRollbackSettings(before);
            _pendingImportSettings = null;
            _pendingImportName = string.Empty;
            Settings.NotifyImportPendingChanged();
            return "导入失败：文件内容无法应用（" + ex.Message + "），当前配置未改动";
        }

        if (!_settingsStore.Save(pending))
        {
            var error = _settingsStore.LastError;
            TryRollbackSettings(before);
            _pendingImportSettings = null;
            _pendingImportName = string.Empty;
            Settings.NotifyImportPendingChanged();
            return "导入失败：写入配置失败：" + error + "，已恢复原配置";
        }

        _pendingImportSettings = null;
        _pendingImportName = string.Empty;
        Settings.NotifyImportPendingChanged();
        await Portfolio.RefreshAsync().ConfigureAwait(true);
        return $"已导入：{name}（旧配置已备份为 settings.json.bak）";
    }

    private static double FiniteOr(double value, double fallback) =>
        double.IsFinite(value) ? value : fallback;

    private void TryRollbackSettings(AppSettings previous)
    {
        try
        {
            ApplySettings(previous);
        }
        catch (Exception rollbackError)
        {
            Common.AppLog.Error("回滚导入前配置失败", rollbackError);
        }
    }

    /// <summary>取消还未确认的导入，不改动记忆中的配置与磁盘文件。</summary>
    public string CancelPendingImport()
    {
        _pendingImportSettings = null;
        _pendingImportName = string.Empty;
        Settings.NotifyImportPendingChanged();
        return "已取消导入，当前配置未改动";
    }

    private const int MaxImportChars = 4 * 1024 * 1024;

    private static bool TryValidateImportJson(string json, out string error)
    {
        error = string.Empty;
        try
        {
            // 与源生成反序列化器保持同样严格：不允许注释 / 尾逗号，避免“预检通过、应用失败”。
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions
            {
                MaxDepth = 64,
            });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("portfolio", out var portfolio) ||
                portfolio.ValueKind != JsonValueKind.Object ||
                !root.TryGetProperty("version", out var version) ||
                version.ValueKind != JsonValueKind.Number)
            {
                error = "不是 JaSeq 持仓统筹导出的配置文件（缺少 version / portfolio）。请选择「导出配置」生成的 JSON。";
                return false;
            }

            return true;
        }
        catch (JsonException)
        {
            error = "文件不是有效的 JSON。";
            return false;
        }
    }

    private static bool NormalizeImportedSettings(AppSettings settings, out string error)
    {
        error = string.Empty;
        settings.Watchlist ??= new List<WatchlistEntry>();
        settings.WatchItems ??= new List<WatchItem>();
        settings.Trades ??= new List<TradeEntry>();
        settings.Alerts ??= new List<AlertRule>();
        settings.RealtimePriority ??= new List<string>();
        settings.DailyPriority ??= new List<string>();
        settings.Layout ??= new List<LayoutWidgetSetting>();
        settings.Portfolio ??= PortfolioSettings.CreateDefault();
        settings.Portfolio.VisibleColumns ??= new List<string>();
        settings.Portfolio.Holdings ??= new List<HoldingEntry>();

        settings.Watchlist.RemoveAll(x => x is null);
        settings.WatchItems.RemoveAll(x => x is null);
        settings.Trades.RemoveAll(x => x is null);
        settings.Alerts.RemoveAll(x => x is null);
        settings.Portfolio.Holdings.RemoveAll(x => x is null);
        settings.Layout.RemoveAll(x => x is null);
        settings.RealtimePriority.RemoveAll(x => x is null);
        settings.DailyPriority.RemoveAll(x => x is null);
        settings.Portfolio.VisibleColumns.RemoveAll(x => x is null);
        settings.ProviderId ??= string.Empty;

        // 下面这些字段在应用阶段会被强转 decimal / 传给 Math.Clamp；NaN、无穷大或 1e300 会在应用配置时抛异常。
        settings.Parameters ??= new BacktestRequest();
        var parameters = settings.Parameters;
        parameters.Symbol ??= "510500";
        parameters.BenchmarkCode ??= IndexCatalog.DefaultCode;
        parameters.BuyDeviation = FiniteOr(parameters.BuyDeviation, -4d);
        parameters.SellDeviation = FiniteOr(parameters.SellDeviation, 5d);
        parameters.InitialCapital = FiniteOr(parameters.InitialCapital, 100000d);
        if (parameters.InitialCapital < 1000d || parameters.InitialCapital > 1_000_000_000_000d) parameters.InitialCapital = 100000d;
        parameters.CommissionRate = FiniteOr(parameters.CommissionRate, 0.0005d);
        parameters.MinCommission = FiniteOr(parameters.MinCommission, 5d);
        parameters.StampDutyRate = FiniteOr(parameters.StampDutyRate, 0d);
        parameters.PositionRatio = FiniteOr(parameters.PositionRatio, 1d);
        parameters.MaPeriod = Math.Clamp(parameters.MaPeriod, 2, 250);
        parameters.LotSize = Math.Clamp(parameters.LotSize, 1, 1000);
        if (parameters.Start == default || parameters.Start.Year < 1990) parameters.Start = DateTime.Today.AddYears(-1);
        if (parameters.End == default || parameters.End.Year > DateTime.Today.Year + 1) parameters.End = DateTime.Today;

        settings.Portfolio.MaPeriod = Math.Clamp(settings.Portfolio.MaPeriod, 2, 250);
        settings.Portfolio.BuyDeviation = Math.Clamp(FiniteOr(settings.Portfolio.BuyDeviation, -5d), -50d, -0.1d);
        settings.Portfolio.SellDeviation = Math.Clamp(FiniteOr(settings.Portfolio.SellDeviation, 5d), 0.1d, 50d);
        settings.Portfolio.RealtimeIntervalSeconds = settings.Portfolio.RealtimeIntervalSeconds <= 0
            ? 1
            : Math.Clamp(settings.Portfolio.RealtimeIntervalSeconds, 1, 60);
        foreach (var h in settings.Portfolio.Holdings)
        {
            h.Symbol ??= string.Empty;
            h.Name ??= string.Empty;
            h.TodayBuyShares = FiniteOr(h.TodayBuyShares, 0d);
            h.TodayBuyPrice = FiniteOr(h.TodayBuyPrice, 0d);
            if (h.TodayBuyShares < 0) h.TodayBuyShares = 0d;
            if (h.TodayBuyShares > h.Shares) h.TodayBuyShares = h.Shares;
            if (h.TodayBuyPrice < 0) h.TodayBuyPrice = 0d;
        }

        foreach (var w in settings.Watchlist)
        {
            w.Symbol ??= string.Empty;
            w.Name ??= string.Empty;
        }
        settings.HotkeyToggleFloat = string.IsNullOrWhiteSpace(settings.HotkeyToggleFloat) ? "Ctrl+Alt+F" : settings.HotkeyToggleFloat;
        settings.Theme = settings.Theme is "system" or "dark" or "light" ? settings.Theme : ThemeManager.System;

        if (settings.Portfolio.Holdings.Count > 5000 || settings.Watchlist.Count > 5000 ||
            settings.WatchItems.Count > 5000 || settings.Trades.Count > 50000 || settings.Alerts.Count > 5000)
        {
            error = "配置中的记录数量过多（持仓 / 自选上限 5000，成交上限 50000），已拒绝导入。";
            return false;
        }

        foreach (var holding in settings.Portfolio.Holdings)
        {
            if (!double.IsFinite(holding.Cost) || !double.IsFinite(holding.Shares) ||
                holding.Cost <= 0 || holding.Shares <= 0)
            {
                error = "配置包含无效持仓（成本价 / 数量必须为正数）；已拒绝导入，当前配置未改动。";
                return false;
            }
        }

        return true;
    }
    /// <summary>注入文件选择器（由桌面/网页/安卓宿主在窗口创建后调用）。</summary>
    public void AttachStorageProvider(IStorageProvider? storageProvider)
    {
        _storageProvider = storageProvider;
    }

    /// <summary>启动时先刷新持仓看板（默认页），回测页在切换时按需自动执行。</summary>
    public async Task InitializeAsync()
    {
        await Portfolio.RefreshAsync().ConfigureAwait(true);

        // 启动自动同步：先刷新最新价与持仓统计；交易时段自动开启监测（1 秒）
        _ = Portfolio.AutoStartAsync();
    }

    /// <summary>重置全部参数为默认值。</summary>
    public void ResetParameters()
    {
        _customBars = null;
        SymbolText = "510500";
        StartDateText = DateTime.Today.AddYears(-1).ToString("yyyy-MM-dd");
        EndDateText = DateTime.Today.ToString("yyyy-MM-dd");
        MaPeriodValue = 20m;
        BuyDeviationValue = -4m;
        SellDeviationValue = 5m;
        InitialCapitalValue = 100000m;
        CommissionPercentValue = 0.05m;
        StampDutyPercentValue = 0m;
        SelectedIndex = Indexes.First(x => x.Code == IndexCatalog.DefaultCode);
        SelectedPosition = PositionOptions[0];
        SelectedSource = SourceOptions[0];
        StatusText = "已恢复默认参数";
        StatusBrush = Palette.Secondary;
    }

    /// <summary>快捷区间：1y / 3y / 5y / all。</summary>
    public void ApplyQuickRange(string key)
    {
        var today = DateTime.Today;
        EndDateText = today.ToString("yyyy-MM-dd");
        StartDateText = key switch
        {
            "3y" => today.AddYears(-3).ToString("yyyy-MM-dd"),
            "5y" => today.AddYears(-5).ToString("yyyy-MM-dd"),
            "all" => "2013-01-01",
            _ => today.AddYears(-1).ToString("yyyy-MM-dd"),
        };

        StatusText = $"区间已切换为 {StartDateText} 至 {EndDateText}";
        StatusBrush = Palette.Secondary;
    }

    /// <summary>策略预设：steady 稳健 / balanced 均衡 / aggressive 激进。</summary>
    public void ApplyPreset(string key)
    {
        switch (key)
        {
            case "steady":
                MaPeriodValue = 60m;
                BuyDeviationValue = -6m;
                SellDeviationValue = 8m;
                break;
            case "aggressive":
                MaPeriodValue = 10m;
                BuyDeviationValue = -3m;
                SellDeviationValue = 4m;
                break;
            default:
                MaPeriodValue = 20m;
                BuyDeviationValue = -4m;
                SellDeviationValue = 5m;
                break;
        }

        StatusText = "已应用策略预设";
        StatusBrush = Palette.Secondary;
    }

    // ==================== 回测 ====================

    /// <summary>执行一次回测并刷新界面数据。</summary>
    public async Task RunAsync()
    {
        if (IsBusy || IsCompareRunning)
        {
            return;
        }

        IsBusy = true;
        RunButtonText = "计算中…";
        StatusText = "正在获取行情并计算偏离率…";
        StatusBrush = Palette.Warn;

        var stopwatch = Stopwatch.StartNew();
        try
        {
            var request = BuildRequest();
            var outcome = await _service
                .RunAsync(request, SelectedSource.Mode, SelectedSource.ProviderId, _customBars)
                .ConfigureAwait(true);
            stopwatch.Stop();

            if (!outcome.Ok)
            {
                ApplyFailure(outcome.Result.Error ?? "回测失败");
                return;
            }

            ApplyOutcome(outcome, stopwatch.Elapsed);

            _detailCache[outcome.Result.Stock.Symbol] = outcome;
            SaveSettings();
        }
        catch (FormatException ex)
        {
            ApplyFailure(ex.Message);
        }
        catch (Exception ex)
        {
            AppLog.Error("回测执行异常", ex);
            ApplyFailure("回测异常：" + ex.Message);
        }
        finally
        {
            IsBusy = false;
            RunButtonText = "开始回测";
        }
    }

    private BacktestRequest BuildRequest()
    {
        if (!SymbolParser.TryParse(SymbolText, out _, out var error))
        {
            throw new FormatException(error);
        }

        var start = ParseDate(StartDateText, "起始日期");
        var end = ParseDate(EndDateText, "截止日期");

        return new BacktestRequest
        {
            Symbol = SymbolText.Trim(),
            BenchmarkCode = SelectedIndex?.Code ?? IndexCatalog.DefaultCode,
            Start = start,
            End = end,
            MaPeriod = (int)(MaPeriodValue ?? 20m),
            BuyDeviation = (double)(BuyDeviationValue ?? -4m),
            SellDeviation = (double)(SellDeviationValue ?? 5m),
            InitialCapital = (double)(InitialCapitalValue ?? 100000m),
            CommissionRate = (double)(CommissionPercentValue ?? 0.05m) / 100d,
            StampDutyRate = (double)(StampDutyPercentValue ?? 0m) / 100d,
            PositionRatio = SelectedPosition?.Ratio ?? 1d,
            MinCommission = 5d,
        };
    }

    /// <summary>
    /// 根据数据平台注册表生成下拉选项：自动 → 各在线平台 → 离线演示。
    /// 新增平台时只需在 <see cref="DataProviderRegistry"/> 注册，界面自动生效。
    /// </summary>
    private static ObservableCollection<SourceOption> BuildSourceOptions()
    {
        var options = new ObservableCollection<SourceOption>
        {
            new(
                "自动（在线优先，失败回退演示数据）",
                DataSourceMode.Auto,
                null,
                "按优先级尝试：" + string.Join(" → ", DataProviderRegistry.AutoChain.Select(p => p.Name)) + "。"),
        };

        foreach (var provider in DataProviderRegistry.OnlineChoices)
        {
            options.Add(new SourceOption(provider.Name, DataSourceMode.Online, provider.Id, provider.Note));
        }

        options.Add(new SourceOption(
            "离线演示数据",
            DataSourceMode.Offline,
            DataProviderRegistry.OfflineProviderId,
            "本地生成的确定性行情，断网、演示或界面预览时使用。"));

        return options;
    }

    /// <summary>解析 yyyy-MM-dd 日期文本，失败时抛出带字段名的格式异常。</summary>
    private static DateTime ParseDate(string? text, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            throw new FormatException($"{fieldName}不能为空，格式为 yyyy-MM-dd。");
        }

        var value = text.Trim();
        if (DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var exact) ||
            DateTime.TryParse(value, CultureInfo.CurrentCulture, DateTimeStyles.None, out exact))
        {
            return exact.Date;
        }

        throw new FormatException($"{fieldName}「{text}」格式不正确，请使用 yyyy-MM-dd。");
    }

    private void ApplyFailure(string message)    {
        StatusText = message;
        StatusBrush = Palette.Up;
        NoticeText = message;
        HasNotice = true;
        AppLog.Error("回测失败：" + message);
    }

    private void ApplyOutcome(BacktestOutcome outcome, TimeSpan elapsed)
    {
        var result = outcome.Result;
        var metrics = result.Metrics;
        var stats = result.DeviationStats;
        var index = IndexCatalog.Get(result.Request.BenchmarkCode);

        ResultTitle = string.IsNullOrWhiteSpace(result.Stock.Name) ? result.Request.Symbol : result.Stock.Name;
        ResultCode = result.Stock.Symbol.ToUpperInvariant();
        ResultSubtitle = $"{Format.Date(result.FirstDate)} → {Format.Date(result.LastDate)} · {result.Request.Describe()}";

        SourceBadge = outcome.IsDemo ? "离线演示数据" : outcome.SourceName;
        SourceBadgeBrush = outcome.IsDemo ? Palette.Warn : Palette.Accent;

        LastUpdatedText = $"更新于 {DateTime.Now:HH:mm:ss} · 耗时 {elapsed.TotalMilliseconds:0} ms";
        StatusText = $"已完成 · {result.Deviations.Count} 个交易日 · {result.Trades.Count} 笔交易";
        StatusBrush = Palette.Accent;

        if (outcome.Messages.Count > 0)
        {
            // 逐笔失败信号可能多达几十条（如每次买入都因资金不足 1 手被跳过），全部铺在结果头部会把手机页面撑到几屏。
            // 只展示前几条，其余折叠为条数提示；完整明细仍保留在日志 / 终端。
            var notices = outcome.Messages
                .Where(m => !string.IsNullOrWhiteSpace(m))
                .Distinct()
                .ToList();
            const int maxNotices = 5;
            NoticeText = notices.Count == 0
                ? string.Empty
                : string.Join("  ", notices.Take(maxNotices))
                  + (notices.Count > maxNotices ? $"  …共 {notices.Count} 条提示，其余已省略" : string.Empty);
            HasNotice = true;
        }
        else
        {
            NoticeText = string.Empty;
            HasNotice = false;
        }

        FillStats(result, index.Name);
        FillMetrics(result, index.Name);
        FillTrades(result);
        FillCharts(result);
    }

    private void FillStats(BacktestResult result, string indexName)
    {
        var m = result.Metrics;
        var d = result.DeviationStats;

        Stats.Clear();
        Stats.Add(new StatItem
        {
            Label = "策略收益率",
            Value = Format.Percent(m.StrategyReturn),
            Sub = $"年化 {Format.Percent(m.AnnualizedReturn)}",
            ValueBrush = Palette.Tone(m.StrategyReturn),
            AccentBrush = Palette.Accent,
        });
        Stats.Add(new StatItem
        {
            Label = $"基准收益 · {indexName}",
            Value = Format.Percent(m.BenchmarkReturn),
            Sub = $"超额 {Format.Percent(m.ExcessReturn)}",
            ValueBrush = Palette.Tone(m.BenchmarkReturn),
            AccentBrush = Palette.Violet,
        });
        Stats.Add(new StatItem
        {
            Label = "个股持有收益",
            Value = Format.Percent(m.StockReturn),
            Sub = "同期买入并持有",
            ValueBrush = Palette.Tone(m.StockReturn),
            AccentBrush = Palette.Muted,
        });
        Stats.Add(new StatItem
        {
            Label = "最大回撤",
            Value = Format.Percent(m.MaxDrawdown),
            Sub = $"{Format.Date(m.MaxDrawdownPeakDate)} → {Format.Date(m.MaxDrawdownTroughDate)}",
            ValueBrush = Palette.Up,
            AccentBrush = Palette.Up,
        });
        Stats.Add(new StatItem
        {
            Label = "当前偏离率",
            Value = Format.Deviation(d.Current),
            Sub = Format.Date(d.CurrentDate),
            ValueBrush = Palette.Tone(d.Current),
            AccentBrush = Palette.Accent,
        });
        Stats.Add(new StatItem
        {
            Label = "区间最大偏离率",
            Value = Format.Deviation(d.Max),
            Sub = $"最小 {Format.Deviation(d.Min)} · 均值 {Format.Deviation(d.Mean)}",
            ValueBrush = Palette.Tone(d.Max),
            AccentBrush = Palette.Warn,
        });
        Stats.Add(new StatItem
        {
            Label = "交易次数 · 胜率",
            Value = $"{m.TradeCount} · {Format.PercentPlain(m.WinRate, 1)}",
            Sub = $"持仓中 {m.OpenTradeCount} 笔",
            ValueBrush = Palette.Text,
            AccentBrush = Palette.Accent,
        });
        Stats.Add(new StatItem
        {
            Label = "夏普比率",
            Value = Format.Number(m.Sharpe, 2),
            Sub = $"年化波动 {Format.PercentPlain(m.AnnualVolatility, 2)}",
            ValueBrush = Palette.Tone(m.Sharpe),
            AccentBrush = Palette.Violet,
        });
    }

    private void FillMetrics(BacktestResult result, string indexName)
    {
        var m = result.Metrics;
        var d = result.DeviationStats;

        MetricGroups.Clear();
        MetricGroups.Add(new MetricGroup
        {
            Title = "收益",
            Items = new[]
            {
                Metric("策略收益率", Format.Percent(m.StrategyReturn), Palette.Tone(m.StrategyReturn)),
                Metric($"基准收益 · {indexName}", Format.Percent(m.BenchmarkReturn), Palette.Tone(m.BenchmarkReturn)),
                Metric("个股持有收益", Format.Percent(m.StockReturn), Palette.Tone(m.StockReturn)),
                Metric("超额收益", Format.Percent(m.ExcessReturn), Palette.Tone(m.ExcessReturn)),
                Metric("年化收益率", Format.Percent(m.AnnualizedReturn), Palette.Tone(m.AnnualizedReturn)),
                Metric("期末净值", Format.Number(m.FinalNav, 4)),
                Metric("期末权益", Format.Money(m.FinalEquity, 0)),
            },
        });

        MetricGroups.Add(new MetricGroup
        {
            Title = "风险",
            Items = new[]
            {
                Metric("最大回撤", Format.Percent(m.MaxDrawdown), Palette.Up),
                Metric("回撤起点", Format.Date(m.MaxDrawdownPeakDate)),
                Metric("回撤低点", Format.Date(m.MaxDrawdownTroughDate)),
                Metric("年化波动率", Format.PercentPlain(m.AnnualVolatility, 2)),
                Metric("夏普比率", Format.Number(m.Sharpe, 2)),
                Metric("持仓占比", Format.PercentPlain(m.Exposure, 1)),
                Metric("交易日数", m.TradingDays.ToString()),
            },
        });

        MetricGroups.Add(new MetricGroup
        {
            Title = "交易",
            Items = new[]
            {
                Metric("已平仓次数", m.TradeCount.ToString()),
                Metric("持仓中", m.OpenTradeCount.ToString()),
                Metric("胜率", Format.PercentPlain(m.WinRate, 1)),
                Metric("盈亏比", Format.Number(m.ProfitFactor, 2)),
                Metric("平均盈利", m.WinCount > 0 ? Format.Money(m.AvgWin, 0) : "—", Palette.Up),
                Metric("平均亏损", m.LossCount > 0 ? Format.Money(m.AvgLoss, 0) : "—", Palette.Down),
                Metric("平均持仓", $"{m.AvgHoldingDays:0.#} 交易日"),
                Metric("累计手续费", Format.Money(m.TotalCommission, 2)),
            },
        });

        MetricGroups.Add(new MetricGroup
        {
            Title = "偏离率",
            Items = new[]
            {
                Metric("当前偏离率", Format.Deviation(d.Current), Palette.Tone(d.Current)),
                Metric("区间均值", Format.Deviation(d.Mean)),
                Metric("标准差", Format.Number(d.Std, 2)),
                Metric("最大值", $"{Format.Deviation(d.Max)} · {Format.Date(d.MaxDate)}", Palette.Up),
                Metric("最小值", $"{Format.Deviation(d.Min)} · {Format.Date(d.MinDate)}", Palette.Down),
                Metric("均线上方占比", Format.PercentPlain(d.AboveMaRatio, 1)),
                Metric("买入信号 / 卖出信号", $"{d.BuySignals} / {d.SellSignals}"),
            },
        });
    }

    private static MetricItem Metric(string label, string value, IBrush? brush = null) =>
        new() { Label = label, Value = value, ValueBrush = brush ?? Palette.Text };

    private void FillTrades(BacktestResult result)
    {
        Trades.Clear();

        foreach (var trade in result.Trades)
        {
            Trades.Add(new TradeRow
            {
                No = trade.No.ToString(),
                EntryDate = Format.Date(trade.EntryDate),
                EntryPrice = Format.Price(trade.EntryPrice),
                ExitDate = trade.IsOpen ? "—" : Format.Date(trade.ExitDate ?? default),
                ExitPrice = trade.IsOpen ? "—" : Format.Price(trade.ExitPrice ?? 0d),
                Shares = trade.Shares.ToString("N0"),
                Profit = (trade.Profit >= 0 ? "+" : "-") + Format.Money(Math.Abs(trade.Profit), 0),
                Return = Format.Percent(trade.ReturnRate),
                HoldingDays = trade.IsOpen ? "—" : trade.HoldingDays.ToString(),
                Status = trade.Status,
                ProfitBrush = trade.Profit >= 0 ? Palette.Up : Palette.Down,
                StatusBrush = trade.IsOpen ? Palette.Warn : Palette.Secondary,
            });
        }

        HasTrades = Trades.Count > 0;
        TradeCountText = $"共 {Trades.Count} 笔 · 持仓中 {result.Metrics.OpenTradeCount} 笔";
    }

    private void FillCharts(BacktestResult result)
    {
        DeviationChart = ChartBuilder.BuildDeviation(result);
        PriceChart = ChartBuilder.BuildPrice(result);
        EquityChart = ChartBuilder.BuildEquity(result);

        PriceLegend = new ObservableCollection<LegendItem>
        {
            new() { Name = "收盘价", Brush = Palette.Text },
            new() { Name = $"均线 MA{result.Request.MaPeriod}", Brush = Palette.Warn },
            new() { Name = "买入点", Brush = Palette.Up },
            new() { Name = "卖出点", Brush = Palette.Down },
        };
    }

    private void ResetResultPlaceholders()
    {
        Stats.Clear();
        Stats.Add(new StatItem { Label = "策略收益率", Value = "—", Sub = "等待回测", AccentBrush = Palette.Accent });
        Stats.Add(new StatItem { Label = "基准收益", Value = "—", Sub = "选择指数后可对比", AccentBrush = Palette.Violet });
        Stats.Add(new StatItem { Label = "个股持有收益", Value = "—", Sub = "同期买入并持有", AccentBrush = Palette.Muted });
        Stats.Add(new StatItem { Label = "最大回撤", Value = "—", Sub = "基于每日净值", AccentBrush = Palette.Up });
        Stats.Add(new StatItem { Label = "当前偏离率", Value = "—", Sub = "最新交易日", AccentBrush = Palette.Accent });
        Stats.Add(new StatItem { Label = "区间最大偏离率", Value = "—", Sub = "含发生日期", AccentBrush = Palette.Warn });
        Stats.Add(new StatItem { Label = "交易次数 · 胜率", Value = "—", Sub = "已平仓统计", AccentBrush = Palette.Accent });
        Stats.Add(new StatItem { Label = "夏普比率", Value = "—", Sub = "无风险利率 2%", AccentBrush = Palette.Violet });

        MetricGroups.Clear();
        Trades.Clear();
        HasTrades = false;
        TradeCountText = "共 0 笔";
    }

    private async Task ImportCsvAsync()
    {
        if (_storageProvider is null)
        {
            ApplyFailure("当前平台不支持文件选择，请把 CSV 放在可访问目录后重试。");
            return;
        }

        try
        {
            var files = await _storageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "选择日线 CSV 文件",
                AllowMultiple = false,
                FileTypeFilter = new[]
                {
                    new FilePickerFileType("CSV / 文本") { Patterns = new[] { "*.csv", "*.txt" } },
                    new FilePickerFileType("所有文件") { Patterns = new[] { "*" } },
                },
            }).ConfigureAwait(true);

            if (files.Count == 0)
            {
                return;
            }

            var file = files[0];
            await using var stream = await file.OpenReadAsync().ConfigureAwait(true);
            using var reader = new StreamReader(stream);
            var text = await reader.ReadToEndAsync().ConfigureAwait(true);

            if (!CsvBarLoader.TryLoad(text, out var bars, out var error))
            {
                ApplyFailure("CSV 解析失败：" + error);
                return;
            }

            var name = Path.GetFileNameWithoutExtension(file.Name);
            _customBars = new BarSeries
            {
                Symbol = name,
                Name = name,
                SourceName = "本地 CSV",
                IsDemo = true,
                Bars = bars,
            };

            SymbolText = name;
            SymbolHint = $"已导入 {bars.Count} 根日线（{bars[0].Date:yyyy-MM-dd} 起）";
            SourceBadge = "本地 CSV";
            SourceBadgeBrush = Palette.Warn;
            StatusText = "CSV 导入成功，正在回测…";
            StatusBrush = Palette.Warn;

            await RunAsync().ConfigureAwait(true);
        }
        catch (Exception ex)
        {
            AppLog.Error("CSV 导入异常", ex);
            ApplyFailure("CSV 导入失败：" + ex.Message);
        }
    }

    // ==================== 自选股与多标的对比 ====================

    /// <summary>自选股列表。</summary>
    public ObservableCollection<WatchlistItem> Watchlist { get; }

    /// <summary>多标的对比结果。</summary>
    public ObservableCollection<CompareRow> CompareRows { get; }

    /// <summary>待添加的代码输入。</summary>
    public string NewSymbolText
    {
        get => _newSymbolText;
        set => SetProperty(ref _newSymbolText, value);
    }

    public bool HasWatchlist
    {
        get => _hasWatchlist;
        private set => SetProperty(ref _hasWatchlist, value);
    }

    public string WatchlistCountText
    {
        get => _watchlistCountText;
        private set => SetProperty(ref _watchlistCountText, value);
    }

    public string CompareButtonText
    {
        get => _compareButtonText;
        private set => SetProperty(ref _compareButtonText, value);
    }

    public bool HasCompare
    {
        get => _hasCompare;
        private set => SetProperty(ref _hasCompare, value);
    }

    public bool IsCompareRunning
    {
        get => _isCompareRunning;
        private set
        {
            if (SetProperty(ref _isCompareRunning, value))
            {
                RunCompareCommand.RaiseCanExecuteChanged();
                RunCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public double CompareProgress
    {
        get => _compareProgress;
        private set => SetProperty(ref _compareProgress, value);
    }

    public string CompareProgressText
    {
        get => _compareProgressText;
        private set => SetProperty(ref _compareProgressText, value);
    }

    public string CompareSummaryText
    {
        get => _compareSummaryText;
        private set => SetProperty(ref _compareSummaryText, value);
    }

    /// <summary>配置持久化状态提示。</summary>
    public string SettingsHint
    {
        get => _settingsHint;
        private set => SetProperty(ref _settingsHint, value);
    }

    /// <summary>
    /// 初始化配置：载入自选股、持仓、上次参数与数据平台。
    /// </summary>
    /// <param name="settingsDirectory">主配置目录（不会被编译清理）。</param>
    /// <param name="locationNote">目录解析说明。</param>
    /// <param name="mirrorDirectory">镜像目录（调试目录 Settings）。</param>
    public void Initialize(string? settingsDirectory, string? locationNote = null, string? mirrorDirectory = null)
    {
        SettingsDirectory = settingsDirectory;
        _settingsStore = new SettingsStore(settingsDirectory, mirrorDirectory);
        var loaded = _settingsStore.Load();
        try
        {
            ApplySettings(loaded);
        }
        catch (Exception ex)
        {
            // 配置能反序列化但应用时异常（极少见的手工编辑 / 旧版坏数据）：不能让应用起不来。
            Common.AppLog.Error("应用配置失败，已回退默认配置", ex);
            _settingsLoadError = "原配置无法应用，已回退默认配置：" + ex.Message;
            ApplySettings(AppSettings.CreateDefault());
        }

        var notes = new List<string>();
        if (!string.IsNullOrWhiteSpace(locationNote))
        {
            notes.Add(locationNote!);
        }

        if (_settingsStore.LoadedFromBackup)
        {
            notes.Add("本次使用备份配置（settings.json.bak）");
        }

        if (!string.IsNullOrWhiteSpace(_settingsLoadError))
        {
            notes.Add(_settingsLoadError!);
        }

        SettingsHint = _settingsStore.IsPersistent
            ? $"配置：{_settingsStore.FilePath}" + (notes.Count > 0 ? " · " + string.Join(" · ", notes) : string.Empty)
            : "当前平台不支持本地文件，配置仅在本次运行内有效";
    }

    /// <summary>配置目录（供「打开配置目录」使用）。</summary>
    public string? SettingsDirectory { get; private set; }

    private void ApplySettings(AppSettings settings)
    {
        // 先应用主题，避免首屏闪一下默认配色
        Portfolio.ApplyLayoutSettings(settings.Layout);

        _hotkeyToggleFloat = string.IsNullOrWhiteSpace(settings.HotkeyToggleFloat) ? "Ctrl+Alt+F" : settings.HotkeyToggleFloat;
        StockLab.UI.Common.GlobalHotkey.Start(_hotkeyToggleFloat, out var hotkeyMsg);
        StockLab.UI.Common.PortfolioShortcuts.Status = hotkeyMsg;
        _realtimePriority = settings.RealtimePriority ?? new List<string>();
        _dailyPriority = settings.DailyPriority ?? new List<string>();
        Portfolio.SetRealtimePriority(_realtimePriority);
        _showHelpHints = settings.ShowHelpHints;
        Portfolio.ShowHelpHints = _showHelpHints;
        Portfolio.ApplyWatchItems(settings.WatchItems ?? new List<WatchItem>());
        Portfolio.ApplyTrades(settings.Trades ?? new List<TradeEntry>());
        Portfolio.ApplyAlerts(settings.Alerts ?? new List<AlertRule>());
        Core.Data.DataProviderRegistry.ApplyPriority(_dailyPriority);
        _themeMode = string.IsNullOrWhiteSpace(settings.Theme) ? ThemeManager.System : settings.Theme!;
        ThemeManager.Apply(_themeMode);
        Settings.Reload();
        Settings.NotifyThemeChanged();
        OnPropertyChanged(nameof(ThemeButtonText));

        foreach (var item in Watchlist)
        {
            item.PropertyChanged -= OnWatchlistItemChanged;
        }

        Watchlist.Clear();

        foreach (var entry in settings.Watchlist)
        {
            if (!SymbolParser.TryParse(entry.Symbol, out var info, out _))
            {
                continue;
            }

            var item = new WatchlistItem
            {
                Symbol = info.TencentId,
                Name = entry.Name,
                IsSelected = entry.Selected,
                IsFromHolding = entry.IsHolding,
            };
            item.PropertyChanged += OnWatchlistItemChanged;
            Watchlist.Add(item);
        }

        // 导入/载入的配置里 parameters 为 null 时要恢复默认参数，providerId 为空要恢复「自动」，
        // 否则“覆盖全部配置”会悄悄保留当前页面的旧参数 / 旧数据平台。
        ApplyParameters(settings.Parameters ?? new BacktestRequest());

        if (!string.IsNullOrWhiteSpace(settings.ProviderId))
        {
            var option = SourceOptions.FirstOrDefault(x =>
                string.Equals(x.ProviderId, settings.ProviderId, StringComparison.OrdinalIgnoreCase));
            if (option is not null)
            {
                SelectedSource = option;
            }
        }
        else
        {
            var auto = SourceOptions.FirstOrDefault(x => x.ProviderId is null);
            if (auto is not null)
            {
                SelectedSource = auto;
            }
        }

        Portfolio.Initialize(settings.Portfolio ?? new PortfolioSettings());

        // 自选股与持仓共用同一份配置：持仓里的标的自动出现在回测页
        SyncWatchlistFromHoldings(dropLegacyDefaults: true);

        RefreshWatchlistCounters();
    }

    /// <summary>
    /// 把持仓同步到自选股列表（同一份配置）。持仓标的标记为「持仓」，手动追加的保留为「自选」。
    /// </summary>
    /// <param name="dropLegacyDefaults">是否清掉旧版本默认种下的示例自选股（已有持仓时）。</param>
    private void SyncWatchlistFromHoldings(bool dropLegacyDefaults)
    {
        var holdings = Portfolio.GetHoldings();
        var holdingSymbols = holdings.Select(h => h.Symbol).ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (dropLegacyDefaults && holdings.Count > 0)
        {
            // 旧版本首次启动会种下这 4 只示例；用户已经配置了持仓时不应再显示
            var legacySeeds = new HashSet<string>(
                new[] { "sh510500", "sh510300", "sh600519", "sz300750" },
                StringComparer.OrdinalIgnoreCase);

            for (var i = Watchlist.Count - 1; i >= 0; i--)
            {
                var item = Watchlist[i];
                if (!item.IsFromHolding && legacySeeds.Contains(item.Symbol) && !holdingSymbols.Contains(item.Symbol))
                {
                    item.PropertyChanged -= OnWatchlistItemChanged;
                    Watchlist.RemoveAt(i);
                }
            }
        }

        // 已从持仓删除的标的，同步移除
        for (var i = Watchlist.Count - 1; i >= 0; i--)
        {
            var item = Watchlist[i];
            if (item.IsFromHolding && !holdingSymbols.Contains(item.Symbol))
            {
                item.PropertyChanged -= OnWatchlistItemChanged;
                Watchlist.RemoveAt(i);
            }
        }

        // 补齐持仓标的
        foreach (var (symbol, name) in holdings)
        {
            var existing = Watchlist.FirstOrDefault(x => string.Equals(x.Symbol, symbol, StringComparison.OrdinalIgnoreCase));
            if (existing is null)
            {
                var item = new WatchlistItem
                {
                    Symbol = symbol,
                    Name = name,
                    IsSelected = true,
                    IsFromHolding = true,
                };
                item.PropertyChanged += OnWatchlistItemChanged;
                Watchlist.Add(item);
            }
            else
            {
                existing.IsFromHolding = true;
                if (string.IsNullOrWhiteSpace(existing.Name) && !string.IsNullOrWhiteSpace(name))
                {
                    existing.Name = name;
                }
            }
        }

        RefreshWatchlistCounters();
    }

    private void ApplyParameters(BacktestRequest parameters)
    {
        parameters.Normalize();

        // Normalize 对 NaN / 无穷大不生效，强转 decimal 前必须换成安全默认值。
        parameters.BuyDeviation = FiniteOr(parameters.BuyDeviation, -4d);
        parameters.SellDeviation = FiniteOr(parameters.SellDeviation, 5d);
        parameters.InitialCapital = FiniteOr(parameters.InitialCapital, 100000d);
        if (parameters.InitialCapital < 1000d || parameters.InitialCapital > 1_000_000_000_000d) parameters.InitialCapital = 100000d;
        parameters.CommissionRate = FiniteOr(parameters.CommissionRate, 0.0005d);
        parameters.MinCommission = FiniteOr(parameters.MinCommission, 5d);
        parameters.StampDutyRate = FiniteOr(parameters.StampDutyRate, 0d);
        parameters.PositionRatio = FiniteOr(parameters.PositionRatio, 1d);

        if (!string.IsNullOrWhiteSpace(parameters.Symbol))
        {
            SymbolText = parameters.Symbol;
        }

        if (IndexCatalog.Exists(parameters.BenchmarkCode))
        {
            SelectedIndex = Indexes.First(x => x.Code == parameters.BenchmarkCode);
        }

        StartDateText = parameters.Start.ToString("yyyy-MM-dd");
        EndDateText = parameters.End.ToString("yyyy-MM-dd");
        MaPeriodValue = parameters.MaPeriod;
        BuyDeviationValue = (decimal)parameters.BuyDeviation;
        SellDeviationValue = (decimal)parameters.SellDeviation;
        InitialCapitalValue = (decimal)parameters.InitialCapital;
        CommissionPercentValue = (decimal)(parameters.CommissionRate * 100d);
        StampDutyPercentValue = (decimal)(parameters.StampDutyRate * 100d);

        var position = PositionOptions.FirstOrDefault(x => Math.Abs(x.Ratio - parameters.PositionRatio) < 0.001d);
        if (position is not null)
        {
            SelectedPosition = position;
        }
    }

    private void SaveSettings()
    {
        if (_settingsStore is null)
        {
            return;
        }

        BacktestRequest? parameters = null;
        try
        {
            parameters = BuildRequest();
        }
        catch (FormatException)
        {
            parameters = null;
        }

        var settings = new AppSettings
        {
            Watchlist = Watchlist
                .Select(x => new WatchlistEntry
                {
                    Symbol = x.Symbol,
                    Name = x.Name,
                    Selected = x.IsSelected,
                    IsHolding = x.IsFromHolding,
                })
                .ToList(),
            Parameters = parameters,
            ProviderId = SelectedSource?.ProviderId ?? string.Empty,
            // 保存用户选择的原始模式（system / dark / light），不能保存已解析的 dark / light；
            // 否则「跟随系统」在第一次保存后就变成固定主题，重启也不再跟随系统。
            Theme = _themeMode,
            WatchItems = Portfolio.ExportWatchItems().ToList(),
            Trades = Portfolio.Trades.ToList(),
            Alerts = Portfolio.Alerts.ToList(),
            Layout = Portfolio.ExportLayout(),
            HotkeyToggleFloat = _hotkeyToggleFloat,
            RealtimePriority = _realtimePriority,
            DailyPriority = _dailyPriority,
            ShowHelpHints = _showHelpHints,
            Portfolio = Portfolio.CollectSettings(),
        };

        var saved = _settingsStore.Save(settings);
        SettingsHint = !_settingsStore.IsPersistent
            ? "当前平台不支持本地文件，配置仅在本次运行内有效"
            : saved
                ? $"已保存 · {_settingsStore.FilePath}"
                : $"保存失败：{_settingsStore.LastError ?? "请检查目录写入权限"}";
        // 保存失败以前只出现在回测页侧栏，用户在持仓页看不到；提升为全局错误条。
        if (!_settingsStore.IsPersistent)
        {
            HasSettingsError = true;
            SettingsErrorText = "当前平台不支持本地文件，本次修改仅在运行期间有效。";
        }
        else if (!saved)
        {
            HasSettingsError = true;
            SettingsErrorText = $"配置保存失败：{_settingsStore.LastError ?? "请检查目录写入权限"}。刚才的修改在重启后会丢失。";
            AppLog.Error(SettingsErrorText);
        }
        else if (HasSettingsError)
        {
            HasSettingsError = false;
            SettingsErrorText = string.Empty;
        }
    }

    private bool _hasSettingsError;

    private string _settingsErrorText = string.Empty;

    /// <summary>配置写入失败 / 不可持久化时，主界面显示可关闭的全局错误条。</summary>
    public bool HasSettingsError
    {
        get => _hasSettingsError;
        private set => SetProperty(ref _hasSettingsError, value);
    }

    /// <summary>全局配置错误文本。</summary>
    public string SettingsErrorText
    {
        get => _settingsErrorText;
        private set => SetProperty(ref _settingsErrorText, value);
    }

    /// <summary>用户确认已知晓本次保存失败。</summary>
    public void DismissSettingsError()
    {
        HasSettingsError = false;
        SettingsErrorText = string.Empty;
    }

    private void OnWatchlistItemChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(WatchlistItem.IsSelected))
        {
            return;
        }

        RefreshWatchlistCounters();
        SaveSettings();
    }

    private void RefreshWatchlistCounters()
    {
        var selected = Watchlist.Count(x => x.IsSelected);
        HasWatchlist = Watchlist.Count > 0;
        WatchlistCountText = $"{Watchlist.Count} 只 · 已选 {selected}";
        CompareButtonText = selected > 0 ? $"回测选中标的（{selected}）" : "回测选中标的";
        UpdateCompareCommandStates();
    }

    private void UpdateCompareCommandStates()
    {
        RunCompareCommand.RaiseCanExecuteChanged();
        RunCommand.RaiseCanExecuteChanged();
    }

    /// <summary>把输入框里的代码加入自选股（自动去重并规范化）。</summary>
    public void AddSymbol()
    {
        if (!SymbolParser.TryParse(NewSymbolText, out var info, out var error))
        {
            ApplyFailure(error);
            return;
        }

        var existing = Watchlist.FirstOrDefault(x =>
            string.Equals(x.Symbol, info.TencentId, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            StatusText = $"{info.Code} 已在自选股中";
            StatusBrush = Palette.Warn;
            return;
        }

        var item = new WatchlistItem { Symbol = info.TencentId, IsSelected = true, IsFromHolding = false };
        item.PropertyChanged += OnWatchlistItemChanged;
        Watchlist.Add(item);

        NewSymbolText = string.Empty;
        RefreshWatchlistCounters();
        SaveSettings();

        StatusText = $"已加入自选股：{info.Code}，点击「{CompareButtonText}」可批量对比";
        StatusBrush = Palette.Accent;
    }

    /// <summary>移除一只自选股；持仓标的必须在持仓页单独确认删除，避免在回测页误删真实持仓。</summary>
    public void RemoveSymbol(WatchlistItem? item)
    {
        if (item is null)
        {
            return;
        }

        var wasHolding = item.IsFromHolding;
        if (wasHolding)
        {
            StatusText = $"{item.ShortCode} 来自当前持仓，请到持仓页删除；回测页的 ✕ 只移除手动添加的自选";
            StatusBrush = Palette.Warn;
            return;
        }

        item.PropertyChanged -= OnWatchlistItemChanged;
        Watchlist.Remove(item);

        RefreshWatchlistCounters();
        SaveSettings();

        StatusText = $"已移出自选 {item.ShortCode}（持仓不受影响）";
        StatusBrush = Palette.Secondary;
    }

    /// <summary>清空对比结果。</summary>
    public void ClearCompare()
    {
        CompareRows.Clear();
        _detailCache.Clear();
        HasCompare = false;
        CompareSummaryText = string.Empty;
    }

    /// <summary>
    /// 对勾选的自选股逐一回测，生成多标的对比表。
    /// </summary>
    public async Task RunCompareAsync()
    {
        if (IsCompareRunning || IsBusy)
        {
            return;
        }

        var targets = Watchlist.Where(x => x.IsSelected).ToList();
        if (targets.Count == 0)
        {
            ApplyFailure("请先在自选股中勾选至少一只标的。");
            return;
        }

        BacktestRequest template;
        try
        {
            template = BuildRequest();
        }
        catch (FormatException ex)
        {
            ApplyFailure(ex.Message);
            return;
        }

        IsCompareRunning = true;
        IsBusy = true;
        HasCompare = true;
        CompareRows.Clear();
        _detailCache.Clear();
        CompareProgress = 0d;
        CompareSummaryText = $"正在回测 {targets.Count} 只标的…";
        StatusText = "多标的回测中…";
        StatusBrush = Palette.Warn;

        var succeeded = 0;
        try
        {
            for (var i = 0; i < targets.Count; i++)
            {
                var item = targets[i];
                CompareProgressText = $"{i + 1}/{targets.Count} · {item.ShortCode}";
                CompareProgress = (double)i / targets.Count;
                StatusText = $"多标的回测中… {i + 1}/{targets.Count} · {item.ShortCode}";

                var request = template.Clone();
                request.Symbol = item.Symbol;

                try
                {
                    var outcome = await _service
                        .RunAsync(request, SelectedSource.Mode, SelectedSource.ProviderId)
                        .ConfigureAwait(true);

                    if (!outcome.Ok)
                    {
                        CompareRows.Add(CompareRow.FromError(item, outcome.Result.Error ?? "回测失败"));
                        continue;
                    }

                    item.Name = outcome.Result.Stock.Name;
                    _detailCache[item.Symbol] = outcome;
                    CompareRows.Add(CompareRow.From(outcome));
                    succeeded++;
                }
                catch (Exception ex)
                {
                    AppLog.Error($"多标的回测失败：{item.Symbol}", ex);
                    CompareRows.Add(CompareRow.FromError(item, ex.Message));
                }
            }

            CompareProgress = 1d;
            CompareProgressText = string.Empty;
            CompareSummaryText = BuildCompareSummary(targets.Count, succeeded);
            StatusText = $"多标的回测完成 · {succeeded}/{targets.Count} 只成功";
            StatusBrush = Palette.Accent;

            var first = targets.FirstOrDefault(t => _detailCache.ContainsKey(t.Symbol));
            if (first is not null)
            {
                LoadDetail(first.Symbol);
            }

            SaveSettings();
        }
        finally
        {
            IsBusy = false;
            IsCompareRunning = false;
        }
    }

    private string BuildCompareSummary(int total, int succeeded)
    {
        var rows = CompareRows.Where(x => !x.HasError).ToList();
        if (rows.Count == 0)
        {
            return $"{total} 只标的全部失败，请检查代码或切换数据源";
        }

        var average = rows.Average(x => x.StrategyValue);
        var beat = rows.Count(x => x.ExcessValue > 0d);
        return $"{succeeded}/{total} 只成功 · 平均策略收益 {Format.Percent(average)} · 跑赢基准 {beat} 只";
    }

    /// <summary>把某只对比标的的明细加载到下方图表区域。</summary>
    public void LoadDetail(string symbol)
    {
        if (!_detailCache.TryGetValue(symbol, out var outcome))
        {
            return;
        }

        ApplyOutcome(outcome, TimeSpan.Zero);
        SymbolText = outcome.Result.Request.Symbol;
        LastUpdatedText = $"多标的回测 · {outcome.SourceName}";
        StatusText = $"正在查看 {outcome.Result.Stock.Name} 的明细";
        StatusBrush = Palette.Accent;
    }
}
