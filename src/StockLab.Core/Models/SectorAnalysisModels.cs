namespace StockLab.Core.Models;

/// <summary>板块（概念 / 行业）实时列表信息。</summary>
public sealed class SectorBoardInfo
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public bool IsConcept { get; set; }

    public double Price { get; set; }

    public double ChangePercent { get; set; }

    public double TurnoverRate { get; set; }

    public double Amount { get; set; }

    public double MarketCap { get; set; }

    /// <summary>近 60 个交易日涨跌幅（%），用于速览与初筛。</summary>
    public double Change60d { get; set; }

    /// <summary>年初至今涨跌幅（%）。</summary>
    public double ChangeYtd { get; set; }

    public double MainNetInflow { get; set; }

    public int UpCount { get; set; }

    public int DownCount { get; set; }

    public int FlatCount { get; set; }

    public string LeaderName { get; set; } = string.Empty;

    public string LeaderCode { get; set; } = string.Empty;

    public double LeaderChangePercent { get; set; }

    /// <summary>无需历史行情的速览强度（0-100）；完整历史加载后以 Metrics.Score.Total 为准。</summary>
    public double QuickScore { get; set; }

    public string TypeLabel => IsConcept ? "概念" : "行业";

    /// <summary>今日主力净流入 / 成交额。</summary>
    public double MainNetRatio => Amount > 0 ? MainNetInflow / Amount : 0d;

    public double UpRatio
    {
        get
        {
            var total = UpCount + DownCount + FlatCount;
            return total > 0 ? (UpCount + FlatCount * 0.5d) / total : 0.5d;
        }
    }
}

/// <summary>板块日线。</summary>
public sealed class SectorDailyBar
{
    public DateOnly Date { get; set; }

    public double Open { get; set; }

    public double High { get; set; }

    public double Low { get; set; }

    public double Close { get; set; }

    public double Volume { get; set; }

    public double Amount { get; set; }

    public double ChangePercent { get; set; }

    public double TurnoverRate { get; set; }
}

/// <summary>板块成分股（领涨龙头）。</summary>
public sealed class SectorLeaderStock
{
    public string Code { get; set; } = string.Empty;

    public string Name { get; set; } = string.Empty;

    public double Price { get; set; }

    public double ChangePercent { get; set; }

    public double Change60d { get; set; }

    public double ChangeYtd { get; set; }

    public double Amount { get; set; }

    public double TurnoverRate { get; set; }

    public double MarketCap { get; set; }

    public double MainNetInflow { get; set; }
}

/// <summary>板块强度分项（每项 0-100，总分 0-100）。</summary>
public sealed class SectorStrengthBreakdown
{
    /// <summary>动量：5 日 / 20 日 / 60 日 / 年初至今。</summary>
    public double Momentum { get; set; }

    /// <summary>趋势：站上 MA20、MA20 > MA60、MA20 斜率、上涨日占比。</summary>
    public double Trend { get; set; }

    /// <summary>相对沪深 300 的超额收益。</summary>
    public double RelativeStrength { get; set; }

    /// <summary>今日主力净流入占成交额比例、5 日 / 60 日成交额扩张。</summary>
    public double Funds { get; set; }

    /// <summary>成分股上涨家数占比。</summary>
    public double Breadth { get; set; }

    /// <summary>换手率与量能扩张。</summary>
    public double Activity { get; set; }

    /// <summary>回撤 / 波动风险扣分（0-12）。</summary>
    public double RiskPenalty { get; set; }

    public double Total { get; set; }
}

/// <summary>一个板块最近 3 个月的趋势与强度指标。</summary>
public sealed class SectorAnalysisMetrics
{
    public DateOnly RangeStart { get; set; }

    public DateOnly RangeEnd { get; set; }

    public int TradingDays { get; set; }

    public double Close { get; set; }

    public double Return5d { get; set; }

    public double Return20d { get; set; }

    public double Return60d { get; set; }

    public double ReturnYtd { get; set; }

    public double BenchmarkReturn20d { get; set; }

    public double BenchmarkReturn60d { get; set; }

    public double ExcessReturn20d { get; set; }

    public double ExcessReturn60d { get; set; }

    public double Ma20 { get; set; }

    public double Ma60 { get; set; }

    /// <summary>MA20 相对 5 个交易日前的变化率。</summary>
    public double Ma20Slope { get; set; }

    /// <summary>区间最大回撤（负数，如 -0.18）。</summary>
    public double MaxDrawdown { get; set; }

    /// <summary>年化波动率。</summary>
    public double Volatility { get; set; }

    public double UpDayRatio { get; set; }

    public double VolumeRatio { get; set; }

    public double AmountRatio { get; set; }

    public double High { get; set; }

    public DateOnly HighDate { get; set; }

    public double Low { get; set; }

    public DateOnly LowDate { get; set; }

    /// <summary>区间内任意连续 20 个交易日的最佳涨幅。</summary>
    public double Best20Return { get; set; }

    public DateOnly Best20Start { get; set; }

    public DateOnly Best20End { get; set; }

    /// <summary>阶段：主升趋势 / 高位回调 / 底部反转 / 弱势下行 / 震荡上行 / 震荡整理。</summary>
    public string Stage { get; set; } = "震荡整理";

    /// <summary>阶段色调：hot / rebound / cooling / weak / neutral。</summary>
    public string StageTone { get; set; } = "neutral";

    /// <summary>量价信号简述。</summary>
    public string Signal { get; set; } = string.Empty;

    public SectorStrengthBreakdown Score { get; set; } = new();

    /// <summary>用于走势图的 3 个月收盘序列。</summary>
    public IReadOnlyList<double> Sparkline { get; set; } = Array.Empty<double>();

    public IReadOnlyList<SectorDailyBar> Bars { get; set; } = Array.Empty<SectorDailyBar>();

    public IReadOnlyList<SectorLeaderStock> Leaders { get; set; } = Array.Empty<SectorLeaderStock>();
}

public sealed class SectorBoardAnalysis
{
    public SectorBoardInfo Board { get; init; } = new();

    public SectorAnalysisMetrics? Metrics { get; init; }

    public double TotalScore => Metrics?.Score.Total ?? Board.QuickScore;
}

public sealed class SectorAnalysisSnapshot
{
    public DateTime FetchedAt { get; init; }

    public IReadOnlyList<SectorBoardInfo> AllBoards { get; init; } = Array.Empty<SectorBoardInfo>();

    public IReadOnlyList<SectorBoardAnalysis> FocusBoards { get; init; } = Array.Empty<SectorBoardAnalysis>();

    public int ConceptCount { get; init; }

    public int IndustryCount { get; init; }

    public int FailedHistoryCount { get; init; }

    public double BenchmarkReturn20d { get; init; }

    public double BenchmarkReturn60d { get; init; }

    /// <summary>概念 + 行业板块列表是否完整加载（接口限流时可能只拿到前几页）。</summary>
    public bool UniverseComplete { get; init; } = true;
}

public sealed class SectorBoardDetail
{
    public SectorBoardInfo Board { get; init; } = new();

    public SectorAnalysisMetrics Metrics { get; init; } = new();
}

public sealed record SectorAnalysisProgress(string Stage, int Done, int Total);
