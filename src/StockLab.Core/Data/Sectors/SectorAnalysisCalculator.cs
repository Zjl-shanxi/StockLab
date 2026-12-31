using StockLab.Core.Models;

namespace StockLab.Core.Data.Sectors;

/// <summary>
/// 板块强度计算：纯函数、无网络依赖，便于单测与复用。
/// 强度 = 动量 30 + 趋势 20 + 相对沪深300 15 + 资金 15 + 市场广度 10 + 活跃度 10 − 风险扣分(0-12)。
/// </summary>
public static class SectorAnalysisCalculator
{
    public static double Normalize(double value, double low, double high) =>
        high > low ? Math.Clamp((value - low) / (high - low) * 100d, 0d, 100d) : 0d;

    /// <summary>基准指数自身近 N 个月的涨跌幅。</summary>
    public static double PeriodReturn(IReadOnlyList<SectorDailyBar> bars, int months)
    {
        if (bars.Count < 2) return 0d;
        var sorted = bars.OrderBy(b => b.Date).ToList();
        var end = sorted[^1].Date;
        return ReturnBetween(sorted, end, end.AddMonths(-months));
    }

    /// <summary>无需历史行情的速览强度（0-100），仅用于从数百个板块中挑出值得计算历史走势的重点板块。</summary>
    public static double QuickScore(SectorBoardInfo board)
    {
        // 只用当日可验证的字段（涨跌幅 / 领涨股 / 主力净流入 / 涨跌家数 / 换手）。
        // 东方财富测试节点的 f24/f25 并不可信（实测与板块日线不一致），不能用于筛选或展示。
        var day = Normalize(board.ChangePercent, -6d, 8d);
        var leader = Normalize(board.LeaderChangePercent, -5d, 15d);
        var funds = Normalize(board.MainNetRatio, -0.10d, 0.10d);
        var breadth = Math.Clamp(board.UpRatio, 0d, 1d) * 100d;
        var activity = Normalize(board.TurnoverRate, 0d, 10d);
        return Math.Clamp(0.35d * day + 0.15d * leader + 0.20d * funds + 0.20d * breadth + 0.10d * activity, 0d, 100d);
    }

    public static SectorAnalysisMetrics Compute(
        SectorBoardInfo board,
        IReadOnlyList<SectorDailyBar> allBars,
        IReadOnlyList<SectorDailyBar> benchmarkBars)
    {
        var bars = allBars.OrderBy(b => b.Date).ToList();
        var benchmark = benchmarkBars.OrderBy(b => b.Date).ToList();
        if (bars.Count == 0)
        {
            return new SectorAnalysisMetrics { Score = new SectorStrengthBreakdown { Total = board.QuickScore } };
        }

        var end = bars[^1].Date;
        var rangeStart = end.AddMonths(-3);
        var firstWindow = bars.FindIndex(b => b.Date >= rangeStart);
        if (firstWindow < 0) firstWindow = 0;
        var window = bars.Skip(firstWindow).ToList();
        if (window.Count == 0) window = bars.TakeLast(1).ToList();

        var close = bars[^1].Close;
        var return5 = TradingDaysReturn(bars, 5);
        var return20 = ReturnBetween(bars, end, end.AddMonths(-1));
        var return60 = ReturnBetween(bars, end, rangeStart);
        var ytdStart = new DateOnly(end.Year, 1, 1);
        var returnYtd = ReturnBetween(bars, end, ytdStart);
        var bench20 = ReturnBetween(benchmark, end, end.AddMonths(-1));
        var bench60 = ReturnBetween(benchmark, end, rangeStart);

        var ma20 = AverageClose(bars, bars.Count - 1, 20);
        var ma60 = AverageClose(bars, bars.Count - 1, 60);
        var prevMa20 = AverageClose(bars, bars.Count - 6, 20);
        var ma20Slope = prevMa20 > 0 ? (ma20 - prevMa20) / prevMa20 : 0d;

        var maxDrawdown = 0d;
        var peak = 0d;
        foreach (var bar in window)
        {
            if (bar.Close > peak) peak = bar.Close;
            if (peak > 0)
            {
                var drawdown = bar.Close / peak - 1d;
                if (drawdown < maxDrawdown) maxDrawdown = drawdown;
            }
        }

        var dailyReturns = new List<double>();
        for (var i = Math.Max(1, firstWindow); i < bars.Count; i++)
        {
            var prev = bars[i - 1].Close;
            if (prev > 0) dailyReturns.Add(bars[i].Close / prev - 1d);
        }

        var recentReturns = dailyReturns.TakeLast(Math.Min(60, dailyReturns.Count)).ToList();
        var volatility = 0d;
        if (recentReturns.Count >= 5)
        {
            var mean = recentReturns.Average();
            var variance = recentReturns.Sum(r => (r - mean) * (r - mean)) / (recentReturns.Count - 1);
            volatility = Math.Sqrt(Math.Max(0d, variance)) * Math.Sqrt(250d);
        }

        var upDays = 0;
        var compared = 0;
        for (var i = Math.Max(1, firstWindow); i < bars.Count; i++)
        {
            if (bars[i - 1].Close <= 0) continue;
            compared++;
            if (bars[i].Close > bars[i - 1].Close) upDays++;
        }

        var upDayRatio = compared > 0 ? (double)upDays / compared : 0d;
        var volumeRatio = VolumeRatio(bars, select: b => b.Volume);
        var amountRatio = VolumeRatio(bars, select: b => b.Amount);

        var high = window.Max(b => b.High);
        var low = window.Min(b => b.Low);
        var highDate = window.FirstOrDefault(b => b.High == high)?.Date ?? end;
        var lowDate = window.FirstOrDefault(b => b.Low == low)?.Date ?? end;

        var best20 = 0d;
        var best20Start = window[0].Date;
        var best20End = window[0].Date;
        var started = false;
        for (var i = 0; i < window.Count; i++)
        {
            for (var j = i + 1; j < window.Count && j <= i + 20; j++)
            {
                if (window[i].Close <= 0) continue;
                var gain = window[j].Close / window[i].Close - 1d;
                if (!started || gain > best20)
                {
                    started = true;
                    best20 = gain;
                    best20Start = window[i].Date;
                    best20End = window[j].Date;
                }
            }
        }

        var excess20 = return20 - bench20;
        var excess60 = return60 - bench60;
        var momentumScore = 0.10d * Normalize(return5, -0.08d, 0.12d)
                            + 0.35d * Normalize(return20, -0.15d, 0.30d)
                            + 0.35d * Normalize(return60, -0.25d, 0.70d)
                            + 0.20d * Normalize(returnYtd, -0.30d, 1.00d);
        var trendScore = (close > ma20 ? 25d : 0d)
                         + (ma20 >= ma60 ? 25d : 0d)
                         + (ma20Slope > 0d ? 25d : 0d)
                         + 25d * Math.Clamp((upDayRatio - 0.40d) / 0.25d, 0d, 1d);
        var relativeScore = 0.60d * Normalize(excess20, -0.10d, 0.25d)
                            + 0.40d * Normalize(excess60, -0.15d, 0.40d);
        var fundsScore = 0.70d * Normalize(board.MainNetRatio, -0.10d, 0.10d)
                         + 0.30d * Normalize(amountRatio, 0.50d, 2.00d);
        var breadthScore = Math.Clamp(board.UpRatio, 0d, 1d) * 100d;
        var activityScore = 0.50d * Normalize(board.TurnoverRate, 0d, 10d)
                            + 0.50d * Normalize(volumeRatio, 0.50d, 2.50d);
        var riskPenalty = Math.Clamp((-maxDrawdown - 0.08d) / 0.22d, 0d, 1d) * 8d
                          + Math.Clamp((volatility - 0.20d) / 0.40d, 0d, 1d) * 4d;
        var total = Math.Clamp(
            0.30d * momentumScore + 0.20d * trendScore + 0.15d * relativeScore
            + 0.15d * fundsScore + 0.10d * breadthScore + 0.10d * activityScore - riskPenalty,
            0d, 100d);

        var (stage, tone) = ClassifyStage(close, ma20, ma60, return20, return60);
        var signal = stage switch
        {
            "底部反转" => volumeRatio >= 1.15d ? "底部放量" : "底部企稳",
            "高位回调" => volumeRatio >= 1.15d ? "放量回调" : "缩量回调",
            "弱势下行" => "弱势缩量",
            _ => return20 > 0d ? (volumeRatio >= 1.15d ? "量价齐升" : "缩量上行") : (volumeRatio >= 1.15d ? "放量整理" : "缩量整理"),
        };

        return new SectorAnalysisMetrics
        {
            RangeStart = window[0].Date,
            RangeEnd = end,
            TradingDays = window.Count,
            Close = close,
            Return5d = return5,
            Return20d = return20,
            Return60d = return60,
            ReturnYtd = returnYtd,
            BenchmarkReturn20d = bench20,
            BenchmarkReturn60d = bench60,
            ExcessReturn20d = excess20,
            ExcessReturn60d = excess60,
            Ma20 = ma20,
            Ma60 = ma60,
            Ma20Slope = ma20Slope,
            MaxDrawdown = maxDrawdown,
            Volatility = volatility,
            UpDayRatio = upDayRatio,
            VolumeRatio = volumeRatio,
            AmountRatio = amountRatio,
            High = high,
            HighDate = highDate,
            Low = low,
            LowDate = lowDate,
            Best20Return = started ? best20 : 0d,
            Best20Start = best20Start,
            Best20End = best20End,
            Stage = stage,
            StageTone = tone,
            Signal = signal,
            Score = new SectorStrengthBreakdown
            {
                Momentum = momentumScore,
                Trend = trendScore,
                RelativeStrength = relativeScore,
                Funds = fundsScore,
                Breadth = breadthScore,
                Activity = activityScore,
                RiskPenalty = riskPenalty,
                Total = total,
            },
            Sparkline = window.Select(b => b.Close).ToList(),
            Bars = window,
        };
    }

    private static (string Stage, string Tone) ClassifyStage(
        double close, double ma20, double ma60, double return20, double return60)
    {
        if (return20 > 0.06d && return60 > 0.12d && close > ma20 && ma20 >= ma60) return ("主升趋势", "hot");
        if (return60 > 0.12d && return20 < -0.03d) return ("高位回调", "cooling");
        if (return60 < 0d && return20 > 0.05d && close > ma20) return ("底部反转", "rebound");
        if (return60 < -0.08d && return20 < 0d && close < ma20) return ("弱势下行", "weak");
        if (return60 > 0d && close > ma20) return ("震荡上行", "neutral");
        return ("震荡整理", "neutral");
    }

    private static double AverageClose(IReadOnlyList<SectorDailyBar> bars, int endIndex, int period)
    {
        if (bars.Count == 0 || endIndex < 0) return 0d;
        var end = Math.Min(endIndex, bars.Count - 1);
        var start = Math.Max(0, end - period + 1);
        var count = end - start + 1;
        if (count <= 0) return 0d;
        var sum = 0d;
        for (var i = start; i <= end; i++) sum += bars[i].Close;
        return sum / count;
    }

    private static double TradingDaysReturn(IReadOnlyList<SectorDailyBar> bars, int days)
    {
        if (bars.Count <= days) return bars.Count >= 2 && bars[0].Close > 0 ? bars[^1].Close / bars[0].Close - 1d : 0d;
        var baseline = bars[bars.Count - 1 - days].Close;
        return baseline > 0 ? bars[^1].Close / baseline - 1d : 0d;
    }

    /// <summary>区间收益：以 startDate 之前最近一根收盘为基准。</summary>
    private static double ReturnBetween(IReadOnlyList<SectorDailyBar> bars, DateOnly endDate, DateOnly startDate)
    {
        if (bars.Count < 2) return 0d;
        var endIndex = LastIndexAtOrBefore(bars, endDate);
        if (endIndex < 0) return 0d;
        var startIndex = FirstIndexAtOrAfter(bars, startDate);
        if (startIndex < 0) startIndex = 0;
        if (startIndex > endIndex) startIndex = endIndex;
        var baselineIndex = startIndex > 0 ? startIndex - 1 : 0;
        if (baselineIndex >= endIndex) return 0d;
        var baseline = bars[baselineIndex].Close;
        return baseline > 0 ? bars[endIndex].Close / baseline - 1d : 0d;
    }

    private static int LastIndexAtOrBefore(IReadOnlyList<SectorDailyBar> bars, DateOnly date)
    {
        for (var i = bars.Count - 1; i >= 0; i--)
        {
            if (bars[i].Date <= date) return i;
        }

        return -1;
    }

    private static int FirstIndexAtOrAfter(IReadOnlyList<SectorDailyBar> bars, DateOnly date)
    {
        for (var i = 0; i < bars.Count; i++)
        {
            if (bars[i].Date >= date) return i;
        }

        return -1;
    }

    private static double VolumeRatio(IReadOnlyList<SectorDailyBar> bars, Func<SectorDailyBar, double> select)
    {
        if (bars.Count < 10) return 1d;
        var slice = bars.Skip(Math.Max(0, bars.Count - 60)).ToList();
        var recent = slice.Skip(Math.Max(0, slice.Count - 5)).ToList();
        var prior = slice.Take(Math.Max(0, slice.Count - 5)).ToList();
        if (recent.Count == 0 || prior.Count == 0) return 1d;
        var recentAvg = recent.Average(select);
        var priorAvg = prior.Average(select);
        return priorAvg > 0 ? recentAvg / priorAvg : 1d;
    }
}
