using StockLab.Core.Models;

namespace StockLab.Core.Services;

/// <summary>因子诊断的一只持仓输入：当前份额、现价与日线。</summary>
public sealed record FactorInput(string Symbol, string Name, double Shares, double Price, BarSeries Series);

/// <summary>单只持仓的因子诊断结果。百分比类字段都以「百分数」存，例如 12.5 表示 +12.5%。</summary>
public sealed record HoldingFactor(
    string Symbol,
    string Name,
    double Price,
    double MarketValue,
    double Weight,
    double? Return20,
    double? Return60,
    double? Return120,
    double? Rs20,
    double? Rs60,
    double? Vol20,
    double? Vol60,
    double? AtrPercent,
    double? VolumeRatio,
    double? Sharpe60,
    double? MaxDrawdown,
    double? Beta250,
    double? Correlation250,
    double? TrendScore,
    double? MacdDif,
    double? MacdDea,
    double? MacdHistogram,
    double? Rsi14,
    double? Adx14,
    string TrendText,
    double? CompositeScore,
    double? RiskContribution);

/// <summary>组合层的持仓集中度与风险贡献。权重、风险贡献都是百分数；HHI 是 0~1 的小数。</summary>
public sealed record FactorSummary(
    int Count,
    DateTime AsOf,
    double TotalMarketValue,
    double Top1Weight,
    double Top5Weight,
    double Hhi,
    double EffectiveCount,
    double? PortfolioVolatility,
    double? WeightedBeta,
    string TopRiskName,
    double? TopRiskContribution);

public sealed record FactorReport(IReadOnlyList<HoldingFactor> Rows, FactorSummary Summary);

/// <summary>
/// 持仓因子诊断：只用现有日线（前复权）与沪深300基准，不依赖外部数据。
/// 指标：20/60/120 日动量、相对强弱 RS20/RS60、MA20/MA60 趋势、20/60 日年化波动、ATR14%、
/// 5 日/前 20 日均量比、60 日夏普（无风险 2%）、250 日最大回撤、250 日 Beta/相关、
/// 综合分（当前持仓组内的相对百分位）以及基于近 60 日收益协方差的风险贡献。
/// </summary>
public static class FactorAnalyzer
{
    private const int TradingDaysPerYear = 250;

    private const double RiskFreeRate = 0.02d;

    private static readonly double[] CompositeWeights = { 0.30d, 0.20d, 0.15d, 0.15d, 0.20d };

    public static FactorReport Compute(IReadOnlyList<FactorInput>? inputs, BarSeries? benchmark = null)
    {
        var valid = inputs?
            .Where(i => i.Shares > 0 && i.Price > 0 && i.Series is { Bars.Count: > 1 })
            .ToList() ?? new List<FactorInput>();

        if (valid.Count == 0)
        {
            return new FactorReport(
                Array.Empty<HoldingFactor>(),
                new FactorSummary(0, default, 0, 0, 0, 0, 0, null, null, string.Empty, null));
        }

        var totalValue = valid.Sum(i => i.Shares * i.Price);
        if (totalValue <= 1e-9)
        {
            return new FactorReport(
                Array.Empty<HoldingFactor>(),
                new FactorSummary(0, default, 0, 0, 0, 0, 0, null, null, string.Empty, null));
        }

        var n = valid.Count;
        var weights = new double[n];
        var data = new HoldingData[n];
        for (var i = 0; i < n; i++)
        {
            var input = valid[i];
            var bars = input.Series.Bars;
            var value = input.Shares * input.Price;
            weights[i] = value / totalValue;

            var item = new HoldingData
            {
                Symbol = input.Symbol,
                Name = input.Name,
                Price = input.Price,
                MarketValue = value,
                Weight = weights[i] * 100d,
                Return20 = PeriodReturn(bars, 20),
                Return60 = PeriodReturn(bars, 60),
                Return120 = PeriodReturn(bars, 120),
                Vol20 = AnnualVolatility(bars, 20),
                Vol60 = AnnualVolatility(bars, 60),
                AtrPercent = AtrPercent(bars, 14),
                VolumeRatio = VolumeRatio(bars),
                MaxDrawdown = MaxDrawdown(bars, 250),
                LastDate = bars[^1].Date,
            };

            if (TryPeriodReturn(bars, 20, out var r20, out var start20))
            {
                item.Rs20 = RelativeReturn(benchmark, start20, bars[^1].Date, r20);
            }

            if (TryPeriodReturn(bars, 60, out var r60, out var start60))
            {
                item.Rs60 = RelativeReturn(benchmark, start60, bars[^1].Date, r60);
            }

            if (item.Return60 is { } r60Value && item.Vol60 is { } v60 && 1d + r60Value / 100d > 0)
            {
                var annualized = (Math.Pow(1d + r60Value / 100d, (double)TradingDaysPerYear / 60d) - 1d) * 100d;
                item.Sharpe60 = v60 > 1e-9 ? (annualized - RiskFreeRate * 100d) / v60 : null;
            }

        var (trendScore, trendText) = Trend(bars);
        item.TrendScore = trendScore;
        item.TrendText = trendText;

        var (dif, dea, histogram) = Macd(bars, 12, 26, 9);
        item.MacdDif = dif;
        item.MacdDea = dea;
        item.MacdHistogram = histogram;
        item.Rsi14 = Rsi(bars, 14);
        item.Adx14 = Adx(bars, 14);

            if (benchmark is { Bars.Count: > 1 })
            {
                var (beta, correlation) = BetaAndCorrelation(bars, benchmark, 250);
                item.Beta250 = beta;
                item.Correlation250 = correlation;
            }

            data[i] = item;
        }

        // 风险贡献：近 60 个共同交易日的收益协方差
        var cov = ComputeRiskContributions(valid, weights);
        if (cov is { } risk)
        {
            for (var i = 0; i < n; i++)
            {
                data[i].RiskContribution = risk.Contributions[i];
            }

            for (var i = 0; i < n; i++)
            {
                if (data[i].RiskContribution is null && n == 1)
                {
                    data[i].RiskContribution = 100d;
                }
            }
        }

        // 综合分：当前持仓组内的相对百分位（不是绝对收益预测）
        ComputeCompositeScores(data);

        var rows = data.Select(d => d.ToRecord()).ToList();
        var asOf = rows.Count > 0 ? data.Max(d => d.LastDate) : default;
        var sortedWeights = weights.OrderByDescending(w => w).ToList();
        var hhi = sortedWeights.Sum(w => w * w);
        var top5 = sortedWeights.Take(5).Sum(w => w) * 100d;

        double? weightedBeta = null;
        var betaWeight = 0d;
        var betaSum = 0d;
        for (var i = 0; i < n; i++)
        {
            if (data[i].Beta250 is { } beta)
            {
                betaSum += weights[i] * beta;
                betaWeight += weights[i];
            }
        }

        if (betaWeight > 1e-9)
        {
            weightedBeta = betaSum / betaWeight;
        }

        string topRiskName = string.Empty;
        double? topRisk = null;
        for (var i = 0; i < n; i++)
        {
            if (data[i].RiskContribution is { } rc && (topRisk is null || rc > topRisk))
            {
                topRisk = rc;
                topRiskName = data[i].Name.Length > 0 ? data[i].Name : data[i].Symbol;
            }
        }

        var summary = new FactorSummary(
            n,
            asOf,
            totalValue,
            sortedWeights[0] * 100d,
            top5,
            hhi,
            hhi > 1e-9 ? 1d / hhi : 0d,
            cov?.PortfolioVolatility,
            weightedBeta,
            topRiskName,
            topRisk);

        return new FactorReport(rows, summary);
    }

    private sealed class HoldingData
    {
        public string Symbol = string.Empty;
        public string Name = string.Empty;
        public double Price;
        public double MarketValue;
        public double Weight;
        public double? Return20, Return60, Return120;
        public double? Rs20, Rs60;
        public double? Vol20, Vol60;
        public double? AtrPercent;
        public double? VolumeRatio;
        public double? Sharpe60;
        public double? MaxDrawdown;
        public double? Beta250, Correlation250;
        public double? TrendScore;
        public double? MacdDif, MacdDea, MacdHistogram;
        public double? Rsi14, Adx14;
        public string TrendText = "—";
        public double? CompositeScore;
        public double? RiskContribution;
        public DateTime LastDate;

        public HoldingFactor ToRecord() => new(
            Symbol, Name, Price, MarketValue, Weight,
            Return20, Return60, Return120, Rs20, Rs60, Vol20, Vol60,
            AtrPercent, VolumeRatio, Sharpe60, MaxDrawdown, Beta250, Correlation250,
            TrendScore, MacdDif, MacdDea, MacdHistogram, Rsi14, Adx14,
            TrendText, CompositeScore, RiskContribution);
    }

    private static void ComputeCompositeScores(HoldingData[] data)
    {
        if (data.Length < 2)
        {
            return;
        }

        // 顺序：60 日动量（高好）、RS60（高好）、趋势分（高好）、60 日波动（低好）、60 日夏普（高好）
        var components = new Func<HoldingData, double?>[]
        {
            d => d.Return60,
            d => d.Rs60,
            d => d.TrendScore,
            d => d.Vol60 is { } v ? -v : null,
            d => d.Sharpe60,
        };

        var ranks = new double?[data.Length][];
        for (var i = 0; i < data.Length; i++)
        {
            ranks[i] = new double?[components.Length];
        }

        for (var c = 0; c < components.Length; c++)
        {
            var pairs = new List<(int Index, double Value)>();
            for (var i = 0; i < data.Length; i++)
            {
                if (components[c](data[i]) is { } value && double.IsFinite(value))
                {
                    pairs.Add((i, value));
                }
            }

            if (pairs.Count < 2)
            {
                continue;
            }

            pairs.Sort((a, b) => a.Value.CompareTo(b.Value));
            var start = 0;
            while (start < pairs.Count)
            {
                var end = start + 1;
                while (end < pairs.Count && Math.Abs(pairs[end].Value - pairs[start].Value) <= 1e-12)
                {
                    end++;
                }

                // 并列值取平均名次
                var averageRank = (start + 1 + end) / 2d;
                var percentile = (averageRank - 1d) / (pairs.Count - 1d) * 100d;
                for (var k = start; k < end; k++)
                {
                    ranks[pairs[k].Index][c] = percentile;
                }

                start = end;
            }
        }

        for (var i = 0; i < data.Length; i++)
        {
            var weighted = 0d;
            var totalWeight = 0d;
            var available = 0;
            for (var c = 0; c < components.Length; c++)
            {
                if (ranks[i][c] is { } rank)
                {
                    weighted += rank * CompositeWeights[c];
                    totalWeight += CompositeWeights[c];
                    available++;
                }
            }

            data[i].CompositeScore = available >= 3 && totalWeight > 1e-9
                ? weighted / totalWeight
                : null;
        }
    }

    private sealed record RiskResult(double PortfolioVolatility, double[] Contributions);

    private static RiskResult? ComputeRiskContributions(IReadOnlyList<FactorInput> inputs, double[] weights)
    {
        var n = inputs.Count;
        if (n == 0)
        {
            return null;
        }

        var dates = inputs
            .SelectMany(i => i.Series.Bars.Select(b => b.Date.Date))
            .Distinct()
            .OrderBy(d => d)
            .ToList();

        if (dates.Count < 3)
        {
            return null;
        }

        const int window = 60;
        var useDates = dates.Count > window + 1 ? dates.Skip(dates.Count - window - 1).ToList() : dates;

        var maps = new List<double[]>();
        foreach (var input in inputs)
        {
            var bars = input.Series.Bars;
            var values = new double[useDates.Count];
            var index = 0;
            var last = bars[0].Close;
            for (var d = 0; d < useDates.Count; d++)
            {
                while (index < bars.Count && bars[index].Date.Date <= useDates[d])
                {
                    last = bars[index].Close;
                    index++;
                }

                values[d] = last;
            }

            maps.Add(values);
        }

        var k = useDates.Count - 1;
        if (k < 10)
        {
            return null;
        }

        var returns = new double[n][];
        for (var i = 0; i < n; i++)
        {
            returns[i] = new double[k];
            for (var t = 0; t < k; t++)
            {
                var prev = maps[i][t];
                returns[i][t] = prev > 1e-12 ? maps[i][t + 1] / prev - 1d : 0d;
            }
        }

        var means = new double[n];
        for (var i = 0; i < n; i++)
        {
            means[i] = returns[i].Average();
        }

        var cov = new double[n, n];
        for (var i = 0; i < n; i++)
        {
            for (var j = i; j < n; j++)
            {
                var sum = 0d;
                for (var t = 0; t < k; t++)
                {
                    sum += (returns[i][t] - means[i]) * (returns[j][t] - means[j]);
                }

                var c = sum / (k - 1);
                cov[i, j] = c;
                cov[j, i] = c;
            }
        }

        var sigmaW = new double[n];
        for (var i = 0; i < n; i++)
        {
            for (var j = 0; j < n; j++)
            {
                sigmaW[i] += cov[i, j] * weights[j];
            }
        }

        var variance = 0d;
        for (var i = 0; i < n; i++)
        {
            variance += weights[i] * sigmaW[i];
        }

        if (variance <= 1e-16 || !double.IsFinite(variance))
        {
            return null;
        }

        var contributions = new double[n];
        for (var i = 0; i < n; i++)
        {
            contributions[i] = double.IsFinite(sigmaW[i])
                ? weights[i] * sigmaW[i] / variance * 100d
                : 0d;
        }

        return new RiskResult(Math.Sqrt(variance) * Math.Sqrt(TradingDaysPerYear) * 100d, contributions);
    }

    private static double? PeriodReturn(IReadOnlyList<Bar> bars, int periods)
        => TryPeriodReturn(bars, periods, out var value, out _) ? value : null;

    private static bool TryPeriodReturn(IReadOnlyList<Bar> bars, int periods, out double value, out DateTime startDate)
    {
        value = 0d;
        startDate = default;
        if (bars.Count <= periods || periods <= 0)
        {
            return false;
        }

        var start = bars[bars.Count - 1 - periods];
        var end = bars[^1];
        startDate = start.Date;
        if (start.Close <= 1e-12)
        {
            return false;
        }

        value = (end.Close / start.Close - 1d) * 100d;
        return double.IsFinite(value);
    }

    private static double? RelativeReturn(BarSeries? benchmark, DateTime start, DateTime end, double stockReturn)
    {
        if (benchmark is not { Bars.Count: > 1 })
        {
            return null;
        }

        double startClose = 0;
        double endClose = 0;
        foreach (var bar in benchmark.Bars)
        {
            if (bar.Date.Date <= start.Date)
            {
                startClose = bar.Close;
            }

            if (bar.Date.Date <= end.Date)
            {
                endClose = bar.Close;
            }
            else
            {
                break;
            }
        }

        if (startClose <= 1e-12 || endClose <= 1e-12)
        {
            return null;
        }

        var benchmarkReturn = (endClose / startClose - 1d) * 100d;
        return stockReturn - benchmarkReturn;
    }

    private static double? AnnualVolatility(IReadOnlyList<Bar> bars, int periods)
    {
        if (bars.Count < periods + 1)
        {
            return null;
        }

        var returns = new List<double>(periods);
        for (var i = bars.Count - periods; i < bars.Count; i++)
        {
            var prev = bars[i - 1].Close;
            if (prev > 1e-12)
            {
                returns.Add(bars[i].Close / prev - 1d);
            }
        }

        if (returns.Count < 2)
        {
            return null;
        }

        var mean = returns.Average();
        var variance = returns.Sum(r => (r - mean) * (r - mean)) / (returns.Count - 1);
        if (variance < 0 || !double.IsFinite(variance))
        {
            return null;
        }

        return Math.Sqrt(variance) * Math.Sqrt(TradingDaysPerYear) * 100d;
    }

    private static double? AtrPercent(IReadOnlyList<Bar> bars, int periods)
    {
        if (bars.Count < periods + 1 || periods <= 0)
        {
            return null;
        }

        var sum = 0d;
        for (var i = bars.Count - periods; i < bars.Count; i++)
        {
            var prev = bars[i - 1].Close;
            var high = bars[i].High;
            var low = bars[i].Low;
            var tr = Math.Max(high - low, Math.Max(Math.Abs(high - prev), Math.Abs(low - prev)));
            sum += tr;
        }

        var atr = sum / periods;
        var close = bars[^1].Close;
        return close > 1e-12 ? atr / close * 100d : null;
    }

    private static double? VolumeRatio(IReadOnlyList<Bar> bars)
    {
        if (bars.Count < 10)
        {
            return null;
        }

        var recentCount = Math.Min(5, bars.Count / 2);
        var recent = 0d;
        for (var i = bars.Count - recentCount; i < bars.Count; i++)
        {
            recent += Math.Max(0d, bars[i].Volume);
        }

        recent /= recentCount;

        var baseCount = Math.Min(20, bars.Count - recentCount);
        if (baseCount <= 0)
        {
            return null;
        }

        var baseline = 0d;
        for (var i = bars.Count - recentCount - baseCount; i < bars.Count - recentCount; i++)
        {
            baseline += Math.Max(0d, bars[i].Volume);
        }

        baseline /= baseCount;
        return baseline > 1e-12 ? recent / baseline : null;
    }

    private static double? MaxDrawdown(IReadOnlyList<Bar> bars, int lookback)
    {
        var start = Math.Max(0, bars.Count - lookback);
        if (bars.Count - start < 2)
        {
            return null;
        }

        var peak = double.MinValue;
        var maxDrawdown = 0d;
        var hasValue = false;
        for (var i = start; i < bars.Count; i++)
        {
            var close = bars[i].Close;
            if (close <= 0)
            {
                continue;
            }

            hasValue = true;
            peak = Math.Max(peak, close);
            maxDrawdown = Math.Min(maxDrawdown, close / peak - 1d);
        }

        return hasValue ? maxDrawdown * 100d : null;
    }

    private static (double? Score, string Text) Trend(IReadOnlyList<Bar> bars)
    {
        if (bars.Count < 20)
        {
            return (null, "—");
        }

        var closes = bars.Select(b => b.Close).ToList();
        var ma20 = closes.TakeLast(20).Average();
        var score = bars[^1].Close > ma20 ? 1 : 0;

        if (bars.Count >= 60)
        {
            var ma60 = closes.TakeLast(60).Average();
            if (ma20 > ma60)
            {
                score++;
            }
        }

        if (bars.Count >= 31)
        {
            var previousMa20 = closes.SkipLast(10).TakeLast(20).Average();
            if (ma20 > previousMa20)
            {
                score++;
            }
        }

        var text = score switch
        {
            >= 3 => "多头排列",
            2 => "偏多",
            1 => "偏弱",
            _ => "空头",
        };
        return (score, text);
    }

    /// <summary>MACD(12,26,9)：DIF = EMA12 − EMA26，DEA = DIF 的 9 日 EMA，柱 = 2 × (DIF − DEA)。</summary>
    private static (double? Dif, double? Dea, double? Histogram) Macd(
        IReadOnlyList<Bar> bars,
        int fast,
        int slow,
        int signal)
    {
        if (bars.Count < slow + signal || fast <= 0 || slow <= 0 || signal <= 0)
        {
            return (null, null, null);
        }

        var emaFast = bars[0].Close;
        var emaSlow = bars[0].Close;
        var dea = 0d;
        var seeded = false;
        var diff = 0d;
        var fastAlpha = 2d / (fast + 1d);
        var slowAlpha = 2d / (slow + 1d);
        var signalAlpha = 2d / (signal + 1d);

        for (var i = 1; i < bars.Count; i++)
        {
            var close = bars[i].Close;
            emaFast += fastAlpha * (close - emaFast);
            emaSlow += slowAlpha * (close - emaSlow);
            diff = emaFast - emaSlow;
            if (!seeded)
            {
                dea = diff;
                seeded = true;
            }
            else
            {
                dea += signalAlpha * (diff - dea);
            }
        }

        var histogram = 2d * (diff - dea);
        if (!double.IsFinite(diff) || !double.IsFinite(dea) || !double.IsFinite(histogram))
        {
            return (null, null, null);
        }

        return (diff, dea, histogram);
    }

    /// <summary>RSI(14)：Wilder 平滑的平均涨幅 / 平均跌幅，0–100；>70 偏热、<30 偏冷。</summary>
    private static double? Rsi(IReadOnlyList<Bar> bars, int period)
    {
        if (bars.Count <= period || period <= 0)
        {
            return null;
        }

        var gainSum = 0d;
        var lossSum = 0d;
        for (var i = 1; i <= period; i++)
        {
            var change = bars[i].Close - bars[i - 1].Close;
            if (change > 0)
            {
                gainSum += change;
            }
            else
            {
                lossSum -= change;
            }
        }

        var avgGain = gainSum / period;
        var avgLoss = lossSum / period;

        for (var i = period + 1; i < bars.Count; i++)
        {
            var change = bars[i].Close - bars[i - 1].Close;
            var gain = change > 0 ? change : 0d;
            var loss = change < 0 ? -change : 0d;
            avgGain = (avgGain * (period - 1) + gain) / period;
            avgLoss = (avgLoss * (period - 1) + loss) / period;
        }

        if (avgLoss <= 1e-12)
        {
            return avgGain <= 1e-12 ? 50d : 100d;
        }

        var rs = avgGain / avgLoss;
        return 100d - 100d / (1d + rs);
    }

    /// <summary>ADX(14)：Wilder 方向运动指标，数值越高趋势越强（>25 趋势较强、<20 多为震荡）。</summary>
    private static double? Adx(IReadOnlyList<Bar> bars, int period)
    {
        if (bars.Count < period * 2 || period <= 0)
        {
            return null;
        }

        var trSmoothed = 0d;
        var plusDmSmoothed = 0d;
        var minusDmSmoothed = 0d;
        var dxSum = 0d;
        var dxCount = 0;
        var adx = 0d;
        var seeded = false;

        for (var i = 1; i < bars.Count; i++)
        {
            var high = bars[i].High;
            var low = bars[i].Low;
            var prevClose = bars[i - 1].Close;
            var prevHigh = bars[i - 1].High;
            var prevLow = bars[i - 1].Low;

            var tr = Math.Max(high - low, Math.Max(Math.Abs(high - prevClose), Math.Abs(low - prevClose)));
            var upMove = high - prevHigh;
            var downMove = prevLow - low;
            var plusDm = upMove > downMove && upMove > 0 ? upMove : 0d;
            var minusDm = downMove > upMove && downMove > 0 ? downMove : 0d;

            if (i <= period)
            {
                trSmoothed += tr;
                plusDmSmoothed += plusDm;
                minusDmSmoothed += minusDm;
                if (i < period)
                {
                    continue;
                }
            }
            else
            {
                trSmoothed = trSmoothed - trSmoothed / period + tr;
                plusDmSmoothed = plusDmSmoothed - plusDmSmoothed / period + plusDm;
                minusDmSmoothed = minusDmSmoothed - minusDmSmoothed / period + minusDm;
            }

            if (trSmoothed <= 1e-12)
            {
                continue;
            }

            var plusDi = 100d * plusDmSmoothed / trSmoothed;
            var minusDi = 100d * minusDmSmoothed / trSmoothed;
            var diSum = plusDi + minusDi;
            var dx = diSum > 1e-12 ? 100d * Math.Abs(plusDi - minusDi) / diSum : 0d;

            if (!seeded)
            {
                dxSum += dx;
                dxCount++;
                if (dxCount >= period)
                {
                    adx = dxSum / period;
                    seeded = true;
                }
            }
            else
            {
                adx = (adx * (period - 1) + dx) / period;
            }
        }

        return seeded && double.IsFinite(adx) ? adx : null;
    }

    private static (double? Beta, double? Correlation) BetaAndCorrelation(
        IReadOnlyList<Bar> bars,
        BarSeries benchmark,
        int lookback)
    {
        var benchmarkCloses = new Dictionary<DateTime, double>();
        foreach (var bar in benchmark.Bars)
        {
            benchmarkCloses[bar.Date.Date] = bar.Close;
        }

        var stock = new List<Bar>();
        var take = Math.Min(lookback + 1, bars.Count);
        for (var i = bars.Count - take; i < bars.Count; i++)
        {
            if (benchmarkCloses.ContainsKey(bars[i].Date.Date))
            {
                stock.Add(bars[i]);
            }
        }

        if (stock.Count < 21)
        {
            return (null, null);
        }

        var stockReturns = new List<double>(stock.Count - 1);
        var benchReturns = new List<double>(stock.Count - 1);
        for (var i = 1; i < stock.Count; i++)
        {
            var s0 = stock[i - 1].Close;
            var b0 = benchmarkCloses[stock[i - 1].Date.Date];
            if (s0 <= 1e-12 || b0 <= 1e-12)
            {
                continue;
            }

            stockReturns.Add(stock[i].Close / s0 - 1d);
            benchReturns.Add(benchmarkCloses[stock[i].Date.Date] / b0 - 1d);
        }

        if (stockReturns.Count < 20)
        {
            return (null, null);
        }

        var sMean = stockReturns.Average();
        var bMean = benchReturns.Average();
        var covariance = 0d;
        var sVar = 0d;
        var bVar = 0d;
        for (var i = 0; i < stockReturns.Count; i++)
        {
            var ds = stockReturns[i] - sMean;
            var db = benchReturns[i] - bMean;
            covariance += ds * db;
            sVar += ds * ds;
            bVar += db * db;
        }

        if (bVar <= 1e-18)
        {
            return (null, null);
        }

        var beta = covariance / bVar;
        var correlation = sVar > 1e-18 ? covariance / Math.Sqrt(sVar * bVar) : 0d;
        return (double.IsFinite(beta) ? beta : null, double.IsFinite(correlation) ? correlation : null);
    }
}
