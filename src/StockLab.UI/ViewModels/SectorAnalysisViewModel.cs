using System.Collections.ObjectModel;
using System.Globalization;
using Avalonia.Media;
using StockLab.Core.Data.Sectors;
using StockLab.Core.Models;
using StockLab.UI.Common;

namespace StockLab.UI.ViewModels;

/// <summary>板块强度分析页：重点板块 3 个月趋势 + 逐板块详情按需加载。</summary>
public sealed class SectorAnalysisViewModel : ViewModelBase
{
    private readonly SectorAnalysisService _service = new();

    private SectorAnalysisSnapshot? _snapshot;

    private const int MaxVisibleRows = 200;

    private readonly List<SectorBoardRowVm> _focusRows = new();

    private readonly List<SectorBoardRowVm> _allRows = new();

    private readonly CancellationTokenSource _lifetime = new();

    private int _detailRequestId;

    private bool _isBusy;

    private bool _isAllMode;

    private bool _isDetailBusy;

    private bool _hasDetail;

    private string _statusText = "正在准备板块分析…";

    private string _updatedText = string.Empty;

    private string _benchmarkText = string.Empty;

    private string _listHintText = string.Empty;

    private string _searchText = string.Empty;

    private string _sortKey = "score";

    private string _detailHint = "点击任一板块，查看近 3 个月走势、强度拆解与领涨龙头。";

    private string _detailName = string.Empty;

    private string _detailCode = string.Empty;

    private string _detailType = string.Empty;

    private string _detailStage = string.Empty;

    private string _detailSummary = string.Empty;

    private string _detailScoreText = "--";

    private string _detailScoreHint = string.Empty;

    private string _detailTokenText = string.Empty;

    private IBrush _detailStageBrush = Palette.Muted;

    private IBrush _detailSparklineBrush = Palette.Accent;

    private IReadOnlyList<double> _detailSparkline = Array.Empty<double>();

    private bool _hasNoLeaders;

    private SectorBoardRowVm? _selectedRow;

    private double _progressValue;

    public SectorAnalysisViewModel()
    {
        RefreshCommand = new AsyncRelayCommand(_ => RefreshAsync(), _ => !IsBusy);
        SetModeCommand = new RelayCommand(p => SetMode(p as string));
        SetSortCommand = new RelayCommand(p => SetSort(p as string));
    }

    /// <summary>仅无头截图工具设置：为 true 时页面打开不自动请求网络（由 LoadDemoData 填充）。</summary>
    public bool AutoLoadEnabled { get; set; } = true;

    public ObservableCollection<SectorHighlightVm> Highlights { get; } = new();

    public ObservableCollection<SectorBoardRowVm> VisibleBoards { get; } = new();

    public ObservableCollection<SectorStatVm> DetailStats { get; } = new();

    public ObservableCollection<SectorScoreVm> DetailScores { get; } = new();

    public ObservableCollection<SectorLeaderRowVm> DetailLeaders { get; } = new();

    public AsyncRelayCommand RefreshCommand { get; }

    public RelayCommand SetModeCommand { get; }

    public RelayCommand SetSortCommand { get; }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                OnPropertyChanged(nameof(IsNotBusy));
                RefreshCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public bool IsNotBusy => !IsBusy;

    public bool IsAllMode
    {
        get => _isAllMode;
        private set
        {
            if (SetProperty(ref _isAllMode, value))
            {
                OnPropertyChanged(nameof(IsFocusMode));
            }
        }
    }

    public bool IsFocusMode => !IsAllMode;

    public bool IsDetailBusy
    {
        get => _isDetailBusy;
        private set
        {
            if (SetProperty(ref _isDetailBusy, value)) OnPropertyChanged(nameof(ShowDetailPlaceholder));
        }
    }

    public bool ShowDetailPlaceholder => !HasDetail && !IsDetailBusy;

    public bool HasDetail
    {
        get => _hasDetail;
        private set
        {
            if (SetProperty(ref _hasDetail, value))
            {
                OnPropertyChanged(nameof(HasNoDetail));
                OnPropertyChanged(nameof(ShowDetailPlaceholder));
            }
        }
    }

    public bool HasNoDetail => !HasDetail;

    public bool HasHighlights => Highlights.Count > 0;

    public bool IsListEmpty => _snapshot is not null && VisibleBoards.Count == 0;

    public bool HasNoLeaders
    {
        get => _hasNoLeaders;
        private set => SetProperty(ref _hasNoLeaders, value);
    }

    public string StatusText
    {
        get => _statusText;
        private set => SetProperty(ref _statusText, value);
    }

    public string UpdatedText
    {
        get => _updatedText;
        private set => SetProperty(ref _updatedText, value);
    }

    public string BenchmarkText
    {
        get => _benchmarkText;
        private set => SetProperty(ref _benchmarkText, value);
    }

    public string ListHintText
    {
        get => _listHintText;
        private set => SetProperty(ref _listHintText, value);
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value ?? string.Empty)) RebuildVisible();
        }
    }

    public double ProgressValue
    {
        get => _progressValue;
        private set => SetProperty(ref _progressValue, value);
    }

    public string SortKey
    {
        get => _sortKey;
        private set
        {
            if (SetProperty(ref _sortKey, value))
            {
                OnPropertyChanged(nameof(IsSortScore), nameof(IsSort1M), nameof(IsSort3M), nameof(IsSortDay), nameof(IsSortFund));
            }
        }
    }

    public bool IsSortScore => SortKey == "score";

    public bool IsSort1M => SortKey == "m1";

    public bool IsSort3M => SortKey == "m3";

    public bool IsSortDay => SortKey == "day";

    public bool IsSortFund => SortKey == "fund";

    public string DetailHint
    {
        get => _detailHint;
        private set => SetProperty(ref _detailHint, value);
    }

    public string DetailName
    {
        get => _detailName;
        private set => SetProperty(ref _detailName, value);
    }

    public string DetailCode
    {
        get => _detailCode;
        private set => SetProperty(ref _detailCode, value);
    }

    public string DetailType
    {
        get => _detailType;
        private set => SetProperty(ref _detailType, value);
    }

    public string DetailStage
    {
        get => _detailStage;
        private set => SetProperty(ref _detailStage, value);
    }

    public string DetailSummary
    {
        get => _detailSummary;
        private set => SetProperty(ref _detailSummary, value);
    }

    public string DetailScoreText
    {
        get => _detailScoreText;
        private set => SetProperty(ref _detailScoreText, value);
    }

    public string DetailScoreHint
    {
        get => _detailScoreHint;
        private set => SetProperty(ref _detailScoreHint, value);
    }

    public string DetailTokenText
    {
        get => _detailTokenText;
        private set => SetProperty(ref _detailTokenText, value);
    }

    public IBrush DetailStageBrush
    {
        get => _detailStageBrush;
        private set => SetProperty(ref _detailStageBrush, value);
    }

    public IBrush DetailSparklineBrush
    {
        get => _detailSparklineBrush;
        private set => SetProperty(ref _detailSparklineBrush, value);
    }

    public IReadOnlyList<double> DetailSparkline
    {
        get => _detailSparkline;
        private set => SetProperty(ref _detailSparkline, value);
    }

    /// <summary>首次打开页面（或数据超过 10 分钟）时加载；页面切换回来不会重复请求。</summary>
    public async Task EnsureLoadedAsync()
    {
        if (!AutoLoadEnabled) return;
        if (IsBusy) return;
        if (_snapshot is not null && DateTime.Now - _snapshot.FetchedAt < TimeSpan.FromMinutes(10)) return;
        await RefreshAsync();
    }

    public async Task RefreshAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        StatusText = "正在加载板块列表与最近 3 个月走势…";
        ProgressValue = 0;
        try
        {
            var progress = new Progress<SectorAnalysisProgress>(p =>
            {
                StatusText = p.Total > 1 ? $"{p.Stage}（{p.Done}/{p.Total}）" : p.Stage;
                ProgressValue = p.Total > 1 ? Math.Clamp((double)p.Done / p.Total * 100d, 0d, 100d) : 10d;
            });
            var snapshot = await _service.FetchAsync(progress, _lifetime.Token);
            ApplySnapshot(snapshot);
            var notes = new List<string>();
            if (!snapshot.UniverseComplete) notes.Add("板块列表仅部分加载（接口限流/网络波动），板块数量可能不完整");
            if (snapshot.FailedHistoryCount > 0) notes.Add($"{snapshot.FailedHistoryCount} 个重点板块历史行情获取失败");
            StatusText = notes.Count > 0
                ? "板块强度计算完成；" + string.Join("；", notes) + "，可稍后刷新重试。"
                : "板块强度计算完成（点击任一板块查看详情）。";
        }
        catch (OperationCanceledException)
        {
            StatusText = "已取消";
        }
        catch (Exception ex)
        {
            StatusText = "加载失败：" + ex.Message;
            if (_snapshot is null) ListHintText = "板块数据加载失败，请检查网络后点「刷新分析」重试。";
        }
        finally
        {
            IsBusy = false;
            ProgressValue = 0;
        }
    }

    private void ApplySnapshot(SectorAnalysisSnapshot snapshot)
    {
        _snapshot = snapshot;
        _focusRows.Clear();
        _allRows.Clear();
        var metricsByCode = snapshot.FocusBoards
            .Where(b => b.Metrics is not null)
            .ToDictionary(b => b.Board.Code, b => b.Metrics!, StringComparer.OrdinalIgnoreCase);
        foreach (var focus in snapshot.FocusBoards)
        {
            _focusRows.Add(new SectorBoardRowVm(focus.Board, focus.Metrics));
        }

        foreach (var board in snapshot.AllBoards)
        {
            metricsByCode.TryGetValue(board.Code, out var metrics);
            _allRows.Add(new SectorBoardRowVm(board, metrics));
        }

        _focusRows.Sort((a, b) => b.TotalScore.CompareTo(a.TotalScore));
        IsAllMode = false;
        SortKey = "score";
        ClearSelection();
        BuildHighlights(snapshot);
        ResetDetail();
        UpdatedText = $"更新于 {snapshot.FetchedAt:HH:mm:ss} · 概念 {snapshot.ConceptCount} 个 / 行业 {snapshot.IndustryCount} 个 · 重点分析 {snapshot.FocusBoards.Count} 个"
            + (snapshot.UniverseComplete ? string.Empty : " · 列表部分加载");
        BenchmarkText = $"沪深300 基准：近 1 月 {SectorFormat.Pct(snapshot.BenchmarkReturn20d)} · 近 3 月 {SectorFormat.Pct(snapshot.BenchmarkReturn60d)}";
        RebuildVisible();
    }

    private void BuildHighlights(SectorAnalysisSnapshot snapshot)
    {
        Highlights.Clear();
        var focus = snapshot.FocusBoards.Where(b => b.Metrics is not null).ToList();
        if (focus.Count == 0)
        {
            OnPropertyChanged(nameof(HasHighlights));
            return;
        }
        AddHighlight("近 1 月主线", focus.OrderByDescending(b => b.Metrics!.Return20d).First(), b => SectorFormat.Pct(b.Metrics!.Return20d) + $" · 强度 {b.TotalScore:0} · 3月 {SectorFormat.Pct(b.Metrics.Return60d)}", Palette.Up);
        AddHighlight("近 3 月领涨", focus.OrderByDescending(b => b.Metrics!.Return60d).First(), b => SectorFormat.Pct(b.Metrics!.Return60d) + $" · 强度 {b.TotalScore:0} · 最佳20日 {SectorFormat.Pct(b.Metrics.Best20Return)}", Palette.Up);
        var rebound = focus.Where(b => b.Metrics!.StageTone == "rebound").OrderByDescending(b => b.Metrics!.Return20d).FirstOrDefault();
        if (rebound is null) rebound = focus.Where(b => b.Metrics!.Return60d < 0).OrderByDescending(b => b.Metrics!.Return20d).FirstOrDefault();
        if (rebound is not null) AddHighlight("底部反转 / 逆势走强", rebound, b => $"{b.Metrics!.Stage} · 近1月 {SectorFormat.Pct(b.Metrics.Return20d)} · 近3月 {SectorFormat.Pct(b.Metrics.Return60d)}", Palette.Warn);
        var cooling = focus.Where(b => b.Metrics!.StageTone is "cooling" or "weak").OrderBy(b => b.Metrics!.Return20d).FirstOrDefault();
        if (cooling is not null) AddHighlight("高位退潮 / 风险提示", cooling, b => $"{b.Metrics!.Stage} · 近1月 {SectorFormat.Pct(b.Metrics.Return20d)} · 最大回撤 {SectorFormat.Pct(b.Metrics.MaxDrawdown)}", Palette.Down);
        OnPropertyChanged(nameof(HasHighlights));
    }

    private void AddHighlight(string label, SectorBoardAnalysis board, Func<SectorBoardAnalysis, string> detail, IBrush brush)
    {
        Highlights.Add(new SectorHighlightVm
        {
            Label = label,
            Title = board.Board.Name,
            Detail = detail(board),
            Brush = brush,
        });
    }

    private void SetMode(string? mode)
    {
        var all = string.Equals(mode, "all", StringComparison.OrdinalIgnoreCase);
        if (IsAllMode == all) return;
        IsAllMode = all;
        RebuildVisible();
    }

    private void SetSort(string? key)
    {
        var allowed = key is "score" or "m1" or "m3" or "day" or "fund";
        if (!allowed) return;
        SortKey = key!;
        RebuildVisible();
    }

    private void RebuildVisible()
    {
        var source = IsAllMode ? _allRows : _focusRows;
        var query = (SearchText ?? string.Empty).Trim();
        IEnumerable<SectorBoardRowVm> rows = source;
        if (query.Length > 0)
        {
            rows = rows.Where(r => r.Name.Contains(query, StringComparison.OrdinalIgnoreCase)
                                   || r.Code.Contains(query, StringComparison.OrdinalIgnoreCase));
        }

        rows = SortKey switch
        {
            "m1" => rows.OrderByDescending(r => r.Metrics?.Return20d ?? double.MinValue),
            "m3" => rows.OrderByDescending(r => r.Metrics?.Return60d ?? double.MinValue),
            "day" => rows.OrderByDescending(r => r.Board.ChangePercent),
            "fund" => rows.OrderByDescending(r => r.Board.MainNetInflow),
            _ => rows.OrderByDescending(r => r.TotalScore),
        };

        var ordered = rows.ToList();
        var matched = ordered.Count;
        VisibleBoards.Clear();
        foreach (var row in ordered.Take(MaxVisibleRows)) VisibleBoards.Add(row);
        var label = IsAllMode ? "全部板块（速览强度）" : "重点板块（完整强度）";
        var suffix = matched > MaxVisibleRows ? $"（仅显示前 {MaxVisibleRows} 个，共匹配 {matched} 个；可用搜索缩小范围）" : string.Empty;
        var modeNote = IsAllMode ? "；速览分只按今日数据计算，点击板块后加载近 3 个月走势与完整强度" : "；未加载历史走势的板块点击后按需计算。";
        ListHintText = query.Length > 0
            ? $"{label} · 搜索「{query}」命中 {matched} 个{suffix}{modeNote}"
            : $"{label} · 共 {matched} 个{suffix}{modeNote}";
        OnPropertyChanged(nameof(IsListEmpty));
    }

    private void ClearSelection()
    {
        if (_selectedRow is not null) _selectedRow.IsSelected = false;
        _selectedRow = null;
    }

    private void ResetDetail()
    {
        HasDetail = false;
        DetailHint = "点击任一板块，查看近 3 个月走势、强度拆解与领涨龙头。";
        DetailStats.Clear();
        DetailScores.Clear();
        DetailLeaders.Clear();
        HasNoLeaders = false;
        DetailSparkline = Array.Empty<double>();
        DetailName = string.Empty;
        DetailCode = string.Empty;
        DetailType = string.Empty;
        DetailStage = string.Empty;
        DetailSummary = string.Empty;
        DetailScoreText = "--";
        DetailScoreHint = string.Empty;
        DetailTokenText = string.Empty;
    }

    /// <summary>点击列表行：显示已有指标并异步补齐（若未算过，则请求历史日线与领涨龙头）。</summary>
    public async Task SelectBoardAsync(SectorBoardRowVm row)
    {
        var requestId = ++_detailRequestId;
        foreach (var other in _focusRows.Concat(_allRows)) other.IsSelected = false;
        row.IsSelected = true;
        _selectedRow = row;
        IsDetailBusy = true;
        HasDetail = false;
        DetailHint = $"正在加载 {row.Name} 的 3 个月走势与领涨龙头…";
        try
        {
            if (!AutoLoadEnabled && row.Metrics is not null)
            {
                // 离线预览：不请求网络，直接用已有示例指标与龙头数据。
                PopulateDetail(row.Board, row.Metrics);
                HasDetail = true;
                return;
            }

            var detail = await _service.LoadDetailAsync(row.Board, row.Metrics, _lifetime.Token);
            if (requestId != _detailRequestId) return;
            if (detail is null)
            {
                DetailHint = $"{row.Name} 暂无足够的 3 个月历史行情（可能是指数/接口限流），请稍后重试。";
                return;
            }

            row.SetMetrics(detail.Metrics);
            PopulateDetail(row.Board, detail.Metrics);
            HasDetail = true;
        }
        catch (Exception ex)
        {
            if (requestId == _detailRequestId)
            {
                DetailHint = $"板块详情加载失败：{ex.Message}";
            }
        }
        finally
        {
            if (requestId == _detailRequestId) IsDetailBusy = false;
        }
    }

    private void PopulateDetail(SectorBoardInfo board, SectorAnalysisMetrics metrics)
    {
        DetailName = board.Name;
        DetailCode = board.Code;
        DetailType = board.TypeLabel;
        DetailStage = $"{metrics.Stage} · {metrics.Signal}";
        DetailStageBrush = SectorBoardRowVm.ToneBrush(metrics.StageTone);
        DetailScoreText = metrics.Score.Total.ToString("0", CultureInfo.InvariantCulture);
        DetailScoreHint = "满分 100 · 已扣风险";
        DetailSummary = $"近 3 月 {SectorFormat.Pct(metrics.Return60d)} · 近 1 月 {SectorFormat.Pct(metrics.Return20d)} · 最佳 20 日 {SectorFormat.Pct(metrics.Best20Return)}（{metrics.Best20Start:MM-dd}→{metrics.Best20End:MM-dd}） · 相对沪深300 {SectorFormat.Pct(metrics.ExcessReturn60d)}";
        DetailSparkline = metrics.Sparkline;
        DetailSparklineBrush = Palette.Tone(metrics.Return60d);
        DetailTokenText = metrics.TradingDays > 0 ? $"区间 {metrics.RangeStart:yyyy-MM-dd} → {metrics.RangeEnd:yyyy-MM-dd} · {metrics.TradingDays} 个交易日" : string.Empty;

        DetailStats.Clear();
        AddStat("区间收益", SectorFormat.Pct(metrics.Return60d), $"{metrics.RangeStart:yyyy-MM-dd} → {metrics.RangeEnd:yyyy-MM-dd}", Palette.Tone(metrics.Return60d));
        AddStat("近 1 月", SectorFormat.Pct(metrics.Return20d), $"沪深300 {SectorFormat.Pct(metrics.BenchmarkReturn20d)} · 超额 {SectorFormat.Pct(metrics.ExcessReturn20d)}", Palette.Tone(metrics.Return20d));
        AddStat("近 5 日", SectorFormat.Pct(metrics.Return5d), "最近 5 个交易日", Palette.Tone(metrics.Return5d));
        AddStat("年初至今", SectorFormat.Pct(metrics.ReturnYtd), "YTD", Palette.Tone(metrics.ReturnYtd));
        AddStat("最大回撤", SectorFormat.Pct(metrics.MaxDrawdown), "区间内峰值到谷底的最大跌幅", Palette.Tone(metrics.MaxDrawdown));
        AddStat("年化波动", (metrics.Volatility * 100d).ToString("0.0", CultureInfo.InvariantCulture) + "%", "日收益标准差 × √250", Palette.Text);
        AddStat("相对沪深300（3月）", SectorFormat.Pct(metrics.ExcessReturn60d), $"基准 {SectorFormat.Pct(metrics.BenchmarkReturn60d)}", Palette.Tone(metrics.ExcessReturn60d));
        AddStat("上涨日占比", (metrics.UpDayRatio * 100d).ToString("0.0", CultureInfo.InvariantCulture) + "%", "区间内收盘上涨天数占比", Palette.Text);
        AddStat("最佳 20 日", SectorFormat.Pct(metrics.Best20Return), $"{metrics.Best20Start:yyyy-MM-dd} → {metrics.Best20End:yyyy-MM-dd}", Palette.Tone(metrics.Best20Return));
        AddStat("区间最高", metrics.High.ToString("0.00", CultureInfo.InvariantCulture), $"{metrics.HighDate:yyyy-MM-dd}", Palette.Text);
        AddStat("区间最低", metrics.Low.ToString("0.00", CultureInfo.InvariantCulture), $"{metrics.LowDate:yyyy-MM-dd}", Palette.Text);
        AddStat("均线", $"MA20 {metrics.Ma20:0.00} / MA60 {metrics.Ma60:0.00}", $"MA20 斜率 {SectorFormat.Pct(metrics.Ma20Slope)}", metrics.Close >= metrics.Ma20 ? Palette.Up : Palette.Down);
        AddStat("量能扩张", $"{metrics.VolumeRatio:0.00}×", $"5 日 / 60 日量比 · 成交额比 {metrics.AmountRatio:0.00}×", metrics.VolumeRatio >= 1.15d ? Palette.Up : Palette.Text);
        AddStat("主力净流入（今日）", SectorFormat.Money(board.MainNetInflow), $"占成交额 {board.MainNetRatio * 100d:0.00}%", Palette.Tone(board.MainNetInflow));
        AddStat("市场广度", $"{board.UpCount} 涨 / {board.DownCount} 跌 / {board.FlatCount} 平", $"上涨占比 {board.UpRatio * 100d:0.0}%", Palette.Text);
        AddStat("今日龙头", string.IsNullOrWhiteSpace(board.LeaderName) ? "—" : $"{board.LeaderName} {SectorFormat.PctValue(board.LeaderChangePercent)}", string.IsNullOrWhiteSpace(board.LeaderCode) ? "实时接口返回" : board.LeaderCode, Palette.Tone(board.LeaderChangePercent));

        DetailScores.Clear();
        AddScore("动量（30%）", metrics.Score.Momentum, metrics.Score.Momentum, Palette.Up);
        AddScore("趋势（20%）", metrics.Score.Trend, metrics.Score.Trend, Palette.Warn);
        AddScore("相对强度（15%）", metrics.Score.RelativeStrength, metrics.Score.RelativeStrength, Palette.Accent);
        AddScore("资金（15%）", metrics.Score.Funds, metrics.Score.Funds, Palette.Violet);
        AddScore("市场广度（10%）", metrics.Score.Breadth, metrics.Score.Breadth, Palette.Down);
        AddScore("活跃度（10%）", metrics.Score.Activity, metrics.Score.Activity, Palette.Warn);
        AddScore("风险扣分（最高 12）", -metrics.Score.RiskPenalty, Math.Clamp(metrics.Score.RiskPenalty / 12d * 100d, 0d, 100d), Palette.Muted, signed: false);

        DetailLeaders.Clear();
        foreach (var leader in metrics.Leaders.Take(6))
        {
            DetailLeaders.Add(new SectorLeaderRowVm(leader));
        }

        HasNoLeaders = DetailLeaders.Count == 0;
    }

    private void AddStat(string label, string value, string hint, IBrush brush) =>
        DetailStats.Add(new SectorStatVm { Label = label, Value = value, Hint = hint, ValueBrush = brush });

    private void AddScore(string label, double value, double bar, IBrush brush, bool signed = true) =>
        DetailScores.Add(new SectorScoreVm
        {
            Label = label,
            ValueText = signed ? value.ToString("0.0", CultureInfo.InvariantCulture) : value.ToString("0.0", CultureInfo.InvariantCulture),
            BarValue = Math.Clamp(bar, 0d, 100d),
            Brush = brush,
        });

    /// <summary>仅无头截图 / 离线预览使用：不请求网络，构造一批示例板块验证布局。</summary>
    public void LoadDemoData()
    {
        var end = DateOnly.FromDateTime(DateTime.Today);
        var benchmark = MakeDemoBars(end, _ => 100d);
        var definitions = new (string Name, string Code, Func<int, double> Close, double DayPct, double Turnover, double Inflow, int Up, int Down, bool Concept)[]
        {
            ("量子安全", "BK9101", i => i < 55 ? 80d * Math.Pow(1.001d, i) : 80d * Math.Pow(1.001d, 55) * Math.Pow(1.018d, i - 55), 4.8d, 8.5d, 2.6e9, 42, 3, true),
            ("创新药", "BK9102", i => i < 62 ? 100d * Math.Pow(1.008d, i) : 100d * Math.Pow(1.008d, 62) * Math.Pow(0.992d, i - 62), -1.2d, 4.1d, 0.8e9, 18, 12, true),
            ("CPO概念", "BK9103", i => i < 50 ? 90d * Math.Pow(1.009d, i) : 90d * Math.Pow(1.009d, 50) * Math.Pow(0.985d, i - 50), -2.6d, 5.2d, -0.9e9, 9, 22, true),
            ("PCB", "BK0707", i => i < 58 ? 110d * Math.Pow(1.005d, i) : 110d * Math.Pow(1.005d, 58) * Math.Pow(0.991d, i - 58), -0.8d, 3.6d, -0.3e9, 13, 15, false),
            ("半导体", "BK1036", i => 100d * Math.Pow(1.0045, i) * (1d + (i % 14 == 7 ? 0.012d : 0d)), 2.1d, 6.3d, 3.1e9, 55, 12, false),
            ("光伏设备", "BK1031", i => i < 51 ? 100d * Math.Pow(0.995d, i) : 100d * Math.Pow(0.995d, 51) * Math.Pow(1.016d, i - 51), 3.4d, 5.6d, 1.4e9, 31, 8, false),
            ("白酒", "BK0896", i => 100d * Math.Pow(0.997d, i), -0.7d, 1.1d, -0.2e9, 4, 16, false),
            ("银行", "BK0475", i => 100d + 3d * Math.Sin(i / 8d), 0.1d, 0.6d, 0.2e9, 12, 10, false),
        };
        var focus = new List<SectorBoardAnalysis>();
        var all = new List<SectorBoardInfo>();
        foreach (var d in definitions)
        {
            var bars = MakeDemoBars(end, d.Close);
            var board = new SectorBoardInfo
            {
                Code = d.Code,
                Name = d.Name,
                IsConcept = d.Concept,
                Price = bars[^1].Close,
                ChangePercent = d.DayPct,
                TurnoverRate = d.Turnover,
                Amount = Math.Abs(d.Inflow) * 12d + 1e9,
                MarketCap = 8e10,
                Change60d = (bars[^1].Close / bars[^20].Close - 1d) * 100d,
                ChangeYtd = (bars[^1].Close / bars[0].Close - 1d) * 100d,
                MainNetInflow = d.Inflow,
                UpCount = d.Up,
                DownCount = d.Down,
                FlatCount = 2,
                LeaderName = d.Name.Length > 1 ? "示例龙头" : "示例",
                LeaderCode = "000001",
                LeaderChangePercent = d.DayPct + 5d,
            };
            board.QuickScore = SectorAnalysisCalculator.QuickScore(board);
            all.Add(board);
            var metrics = SectorAnalysisCalculator.Compute(board, bars, benchmark);
            metrics.Leaders = new[]
            {
                new SectorLeaderStock { Code = "302132", Name = "示例龙头A", Price = 56.8, ChangePercent = 9.98, Change60d = 185.2, ChangeYtd = 210.4, Amount = 3.2e9, MainNetInflow = 4.1e8 },
                new SectorLeaderStock { Code = "688981", Name = "示例龙头B", Price = 88.6, ChangePercent = 7.31, Change60d = 122.7, ChangeYtd = 150.8, Amount = 4.8e9, MainNetInflow = 2.6e8 },
                new SectorLeaderStock { Code = "002371", Name = "示例龙头C", Price = 312.5, ChangePercent = 5.42, Change60d = 96.4, ChangeYtd = 101.9, Amount = 2.4e9, MainNetInflow = 1.2e8 },
            };
            focus.Add(new SectorBoardAnalysis { Board = board, Metrics = metrics });
        }

        var snapshot = new SectorAnalysisSnapshot
        {
            FetchedAt = DateTime.Now,
            AllBoards = all,
            FocusBoards = focus.OrderByDescending(f => f.TotalScore).ToList(),
            ConceptCount = all.Count(b => b.IsConcept),
            IndustryCount = all.Count(b => !b.IsConcept),
            BenchmarkReturn20d = 0.032d,
            BenchmarkReturn60d = 0.085d,
        };
        ApplySnapshot(snapshot);
        UpdatedText = "离线示例数据（仅用于界面预览，不代表真实行情）";
        StatusText = "离线示例数据；点击任一板块可查看 3 个月走势、强度拆解与领涨龙头。";
    }

    private static List<SectorDailyBar> MakeDemoBars(DateOnly end, Func<int, double> closeAt)
    {
        const int count = 78;
        var start = end.AddDays(-(count - 1));
        var bars = new List<SectorDailyBar>(count);
        for (var i = 0; i < count; i++)
        {
            var close = closeAt(i);
            var previous = i == 0 ? close : closeAt(i - 1);
            bars.Add(new SectorDailyBar
            {
                Date = start.AddDays(i),
                Open = previous,
                Close = close,
                High = Math.Max(previous, close) * 1.012d,
                Low = Math.Min(previous, close) * 0.988d,
                Volume = 1e7 * (1d + (i % 10) * 0.03d),
                Amount = 1e9 * (1d + i / 150d),
                ChangePercent = previous > 0 ? (close / previous - 1d) * 100d : 0d,
                TurnoverRate = 2.5d,
            });
        }

        return bars;
    }
}

public sealed class SectorBoardRowVm : ViewModelBase
{
    private bool _isSelected;

    private SectorAnalysisMetrics? _metrics;

    public SectorBoardRowVm(SectorBoardInfo board, SectorAnalysisMetrics? metrics = null)
    {
        Board = board;
        _metrics = metrics;
    }

    public SectorBoardInfo Board { get; }

    public SectorAnalysisMetrics? Metrics => _metrics;

    public bool HasTrend => _metrics is not null;

    public double TotalScore => _metrics?.Score.Total ?? Board.QuickScore;

    public string Name => Board.Name;

    public string Code => Board.Code;

    // 列表项位于 Button 内容中，使用可变 Palette 画刷（而不是 DynamicResource）避免浅色主题下继承到 Button 的浅色前景。
    public IBrush TitleBrush => Palette.Text;

    public IBrush MutedBrush => Palette.Muted;

    public IBrush SecondaryBrush => Palette.Secondary;

    public string TypeLabel => Board.TypeLabel;

    public string ScoreText => TotalScore.ToString("0", CultureInfo.InvariantCulture);

    public string ScoreCaption => HasTrend ? "综合强度" : "速览强度";

    public string Return3MText => _metrics is null ? "—" : SectorFormat.Pct(_metrics.Return60d);

    public IBrush Return3MBrush => _metrics is null ? Palette.Muted : Palette.Tone(_metrics.Return60d);

    public string Return1MText => _metrics is null ? "—" : SectorFormat.Pct(_metrics.Return20d);

    public IBrush Return1MBrush => _metrics is null ? Palette.Muted : Palette.Tone(_metrics.Return20d);

    public string Return5DText => _metrics is null ? "—" : SectorFormat.Pct(_metrics.Return5d);

    public IBrush Return5DBrush => _metrics is null ? Palette.Muted : Palette.Tone(_metrics.Return5d);

    public string InflowText => SectorFormat.Money(Board.MainNetInflow);

    public IBrush InflowBrush => Palette.Tone(Board.MainNetInflow);

    public string TurnoverText => Board.TurnoverRate.ToString("0.0", CultureInfo.InvariantCulture) + "%";

    public string BreadthText => $"{Board.UpCount} 涨 / {Board.DownCount} 跌";

    public string LeaderText => string.IsNullOrWhiteSpace(Board.LeaderName) ? "暂无龙头" : $"{Board.LeaderName} {SectorFormat.PctValue(Board.LeaderChangePercent)}";

    public IBrush LeaderBrush => Palette.Tone(Board.LeaderChangePercent);

    public string StageText => _metrics?.Stage ?? "速览";

    public IBrush StageBrush => ToneBrush(_metrics?.StageTone);

    public IReadOnlyList<double> Sparkline => _metrics?.Sparkline ?? Array.Empty<double>();

    public IBrush SparklineBrush => Palette.Tone(_metrics?.Return60d ?? Board.Change60d / 100d);

    public string SummaryText => _metrics is null
        ? "速览分按今日涨跌 / 主力资金 / 涨跌家数 / 换手计算 · 点击加载近 3 个月走势"
        : $"{_metrics.Stage} · {_metrics.Signal} · 最佳 20 日 {SectorFormat.Pct(_metrics.Best20Return)}（{_metrics.Best20Start:MM-dd}→{_metrics.Best20End:MM-dd}）";

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public void SetMetrics(SectorAnalysisMetrics metrics)
    {
        _metrics = metrics;
        foreach (var name in new[]
                 {
                     nameof(Metrics), nameof(HasTrend), nameof(TotalScore), nameof(ScoreText), nameof(ScoreCaption),
                     nameof(Return3MText), nameof(Return3MBrush), nameof(Return1MText), nameof(Return1MBrush),
                     nameof(Return5DText), nameof(Return5DBrush), nameof(StageText), nameof(StageBrush),
                     nameof(Sparkline), nameof(SparklineBrush), nameof(SummaryText),
                 })
        {
            OnPropertyChanged(name);
        }
    }

    public static IBrush ToneBrush(string? tone) => tone switch
    {
        "hot" => Palette.Up,
        "rebound" => Palette.Warn,
        "cooling" => Palette.Down,
        "weak" => Palette.Down,
        _ => Palette.Muted,
    };
}

public sealed class SectorHighlightVm
{
    public string Label { get; init; } = string.Empty;

    public string Title { get; init; } = string.Empty;

    public string Detail { get; init; } = string.Empty;

    public IBrush Brush { get; init; } = Palette.Muted;
}

public sealed class SectorStatVm
{
    public string Label { get; init; } = string.Empty;

    public string Value { get; init; } = string.Empty;

    public string Hint { get; init; } = string.Empty;

    public IBrush ValueBrush { get; init; } = Palette.Text;
}

public sealed class SectorScoreVm
{
    public string Label { get; init; } = string.Empty;

    public string ValueText { get; init; } = string.Empty;

    public double BarValue { get; init; }

    public IBrush Brush { get; init; } = Palette.Accent;
}

public sealed class SectorLeaderRowVm
{
    public SectorLeaderRowVm(SectorLeaderStock stock)
    {
        Name = stock.Name;
        Code = stock.Code;
        PriceText = stock.Price.ToString("0.00", CultureInfo.InvariantCulture);
        ChangeText = SectorFormat.PctValue(stock.ChangePercent);
        ChangeBrush = Palette.Tone(stock.ChangePercent);
        Return60Text = SectorFormat.Pct(stock.Change60d / 100d);
        Return60Brush = Palette.Tone(stock.Change60d);
        AmountText = SectorFormat.Money(stock.Amount);
        InflowText = SectorFormat.Money(stock.MainNetInflow);
        InflowBrush = Palette.Tone(stock.MainNetInflow);
    }

    public string Name { get; }

    public string Code { get; }

    public string PriceText { get; }

    public string ChangeText { get; }

    public IBrush ChangeBrush { get; }

    public string Return60Text { get; }

    public IBrush Return60Brush { get; }

    public string AmountText { get; }

    public string InflowText { get; }

    public IBrush InflowBrush { get; }
}

internal static class SectorFormat
{
    /// <summary>小数比例 → 带符号百分比，例如 0.1234 → +12.34%。</summary>
    public static string Pct(double ratio) =>
        (ratio >= 0 ? "+" : string.Empty) + (ratio * 100d).ToString("0.00", CultureInfo.InvariantCulture) + "%";

    /// <summary>已经是百分点数值 → 带符号百分比，例如 7.76 → +7.76%。</summary>
    public static string PctValue(double percent) =>
        (percent >= 0 ? "+" : string.Empty) + percent.ToString("0.00", CultureInfo.InvariantCulture) + "%";

    public static string Money(double value)
    {
        var abs = Math.Abs(value);
        var sign = value < 0 ? "-" : string.Empty;
        if (abs >= 1e8) return sign + (abs / 1e8).ToString("0.00", CultureInfo.InvariantCulture) + "亿";
        if (abs >= 1e4) return sign + (abs / 1e4).ToString("0", CultureInfo.InvariantCulture) + "万";
        return sign + abs.ToString("0", CultureInfo.InvariantCulture);
    }
}
