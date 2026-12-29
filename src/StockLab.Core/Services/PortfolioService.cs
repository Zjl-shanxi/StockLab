// ********************************************
//  ClassName：       PortfolioService.cs
//  CreateTime：      2026-11-30  21:46
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  21:56
//  UpdateAuthor：    DeepSeek
// ********************************************

using StockLab.Core.Data;
using StockLab.Core.Indicators;
using StockLab.Core.Models;

namespace StockLab.Core.Services;

/// <summary>
/// 持仓看板计算：按成本 / 数量计算市值、盈亏、日 / 月 / 周期收益、量能与偏离率。
/// 与回测共用同一个 <see cref="MarketDataService"/>，因此同一标的只会联网一次。
/// </summary>
public class PortfolioService
{
    /// <summary>横向拉取的日历天数，覆盖 60 日周期与 250 日均线预热。</summary>
    private const int LookbackDays = 560;

    private readonly MarketDataService _market;

    public PortfolioService(MarketDataService? market = null)
    {
        _market = market ?? new MarketDataService();
    }

    /// <summary>
    /// 计算整个组合（只返回汇总结果）。
    /// </summary>
    public async Task<PortfolioSnapshot> BuildAsync(
        IReadOnlyList<HoldingInput> holdings,
        PortfolioOptions options,
        DataSourceMode mode = DataSourceMode.Auto,
        string? providerId = null,
        CancellationToken cancellationToken = default)
    {
        var result = await BuildDetailedAsync(holdings, options, mode, providerId, cancellationToken).ConfigureAwait(false);
        return result.Snapshot;
    }

    /// <summary>
    /// 计算整个组合，并额外返回每只标的的日线序列，供盘中实时行情在本地重算（不必再联网取历史）。
    /// </summary>
    public async Task<PortfolioBuildResult> BuildDetailedAsync(
        IReadOnlyList<HoldingInput> holdings,
        PortfolioOptions options,
        DataSourceMode mode = DataSourceMode.Auto,
        string? providerId = null,
        CancellationToken cancellationToken = default)
    {
        options.Normalize();

        var metrics = new List<HoldingMetrics>(holdings.Count);
        var series = new Dictionary<string, BarSeries>(StringComparer.OrdinalIgnoreCase);
        var messages = new List<string>();
        var sourceName = string.Empty;
        var isDemo = false;

        foreach (var input in holdings)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!SymbolParser.TryParse(input.Symbol, out var symbol, out var parseError))
            {
                metrics.Add(HoldingMetrics.Failed(input, parseError));
                continue;
            }

            try
            {
                var load = await _market
                    .LoadAsync(symbol, DateTime.Today.AddDays(-LookbackDays), DateTime.Today, mode, providerId, cancellationToken)
                    .ConfigureAwait(false);

                if (string.IsNullOrEmpty(sourceName))
                {
                    sourceName = load.SourceName;
                    isDemo = load.IsDemo;
                }

                if (!string.IsNullOrWhiteSpace(load.FallbackReason) && !messages.Contains(load.FallbackReason!))
                {
                    messages.Add(load.FallbackReason!);
                }

                series[symbol.TencentId] = load.Series;
                metrics.Add(Compute(input, load.Series, options));
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                metrics.Add(HoldingMetrics.Failed(input, ex.Message));
            }
        }

        return new PortfolioBuildResult(
            PortfolioSnapshot.Create(metrics, options, sourceName, isDemo, messages),
            series);
    }

    /// <summary>底层行情服务（用于补挂本地缓存等）。</summary>
    public Data.MarketDataService Market => _market;

    /// <summary>按需加载单只标的的日线（持仓详情 / K 线查看用）。</summary>
    public async Task<BarSeries?> LoadSeriesAsync(SymbolInfo symbol, CancellationToken cancellationToken = default)
    {
        try
        {
            var load = await _market
                .LoadAsync(symbol, DateTime.Today.AddDays(-LookbackDays), DateTime.Today, DataSourceMode.Auto, null, cancellationToken)
                .ConfigureAwait(false);

            return load.Series;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>用实时价重算单只持仓（供界面盘中刷新，不触发任何网络请求）。</summary>
    public static HoldingMetrics Recalculate(
        HoldingInput input,
        BarSeries series,
        PortfolioOptions options,
        RealtimeQuote? quote = null) => Compute(input, series, options, quote);

    /// <summary>单只持仓的指标计算（纯函数，便于单测）。</summary>
    /// <param name="input">持仓录入。</param>
    /// <param name="series">日线序列（至少 2 根）。</param>
    /// <param name="options">偏离率参数。</param>
    /// <param name="quote">盘中实时报价；为 null 时按最后一根日线收盘价计算。</param>
    internal static HoldingMetrics Compute(
        HoldingInput input,
        BarSeries series,
        PortfolioOptions options,
        RealtimeQuote? quote = null)
    {
        var bars = series.Bars;
        if (bars.Count < 2)
        {
            return HoldingMetrics.Failed(input, "行情数据不足，无法计算");
        }

        var last = bars[^1];
        var prev = bars[^2];

        var live = quote is { Price: > 0 };
        var tradeDate = live ? quote!.Time.Date : last.Date;
        var price = live ? quote!.Price : last.Close;

        // 昨收：盘中优先用行情给的昨收；没给时若最后一根日线就是今天，则取前一根，否则取最后一根
        var prevClose = live
            ? quote!.PrevClose > 0
                ? quote.PrevClose
                : last.Date.Date == tradeDate ? bars[^2].Close : last.Close
            : prev.Close;

        var metrics = new HoldingMetrics
        {
            Symbol = series.Symbol,
            Name = string.IsNullOrWhiteSpace(series.Name) ? input.Name : series.Name,
            Cost = input.Cost,
            Shares = input.Shares,
            Price = price,
            PrevClose = prevClose,
            TradeDate = tradeDate,
            Volume = live && quote!.Volume > 0 ? quote.Volume : last.Volume,
            IsLive = live,
            QuoteTime = live ? quote!.Time : last.Date,
        };

        // 本月基准：上月最后一个交易日收盘价（只反映本月价格变化，与「相对成本」的总盈亏口径不同）
        var (monthBase, monthBaseDate) = MonthBasePoint(bars, tradeDate);
        metrics.MonthBasePrice = monthBase;
        metrics.MonthBaseDate = monthBaseDate;
        metrics.MonthChange = monthBase > 1e-9 ? price / monthBase - 1d : 0d;
        metrics.MonthProfit = (price - monthBase) * input.Shares;

        // 今日盈亏：今日买入的部分只算「买入价 → 现价」，其余部分算「昨收 → 现价」
        var todayShares = Math.Clamp(input.TodayBuyShares, 0, input.Shares);
        var baseShares = Math.Max(0d, input.Shares - todayShares);
        var todayProfit = (price - prevClose) * baseShares;
        if (todayShares > 0 && input.TodayBuyPrice > 0)
        {
            todayProfit += (price - input.TodayBuyPrice) * todayShares;
        }
        else
        {
            todayProfit += (price - prevClose) * todayShares;
        }

        metrics.DayProfit = todayProfit;

        // 周期收益
        var periods = options.Periods;
        var returns = new double?[periods.Length];
        for (var i = 0; i < periods.Length; i++)
        {
            var index = bars.Count - 1 - periods[i];
            if (index >= 0 && bars[index].Close > 1e-9)
            {
                returns[i] = price / bars[index].Close - 1d;
            }
        }

        metrics.PeriodReturns = returns;

        // 均线与偏离率：盘中把现价当作「今日收盘」参与均线
        var maBars = live ? WithLiveBar(bars, quote!, last) : bars;
        var ma = MovingAverage.Simple(maBars, options.MaPeriod);
        var maValue = ma[^1];
        metrics.MaValue = maValue ?? 0d;
        if (maValue is > 1e-9)
        {
            metrics.Deviation = (price - maValue.Value) / maValue.Value * 100d;
            metrics.Signal = metrics.Deviation <= options.BuyDeviation
                ? "买入区"
                : metrics.Deviation >= options.SellDeviation
                    ? "卖出区"
                    : "持有区";
        }
        else
        {
            metrics.Signal = "—";
        }

        // 量能
        var averageVolume = bars.Count > 6
            ? bars.Skip(bars.Count - 6).Take(5).Average(b => b.Volume)
            : last.Volume;

        metrics.AvgVolume5 = averageVolume;
        metrics.VolumeRatio = averageVolume > 1e-9 ? metrics.Volume / averageVolume : 0d;

        return metrics;
    }

    /// <summary>把实时价当作「今日收盘」并入日线，用于盘中均线 / 偏离率计算。</summary>
    private static List<Bar> WithLiveBar(IReadOnlyList<Bar> bars, RealtimeQuote quote, Bar last)
    {
        var list = new List<Bar>(bars.Count + 1);
        list.AddRange(bars);

        var high = Math.Max(quote.High, quote.Price);
        var low = quote.Low > 0 ? Math.Min(quote.Low, quote.Price) : Math.Min(last.Low, quote.Price);
        var volume = quote.Volume > 0 ? quote.Volume : last.Volume;

        if (last.Date.Date == quote.Time.Date)
        {
            list[^1] = last with
            {
                Close = quote.Price,
                High = Math.Max(last.High, high),
                Low = Math.Min(last.Low, low),
                Volume = volume,
            };
        }
        else if (quote.Time.Date > last.Date.Date)
        {
            list.Add(new Bar(
                quote.Time.Date,
                quote.Open > 0 ? quote.Open : quote.Price,
                high,
                low,
                quote.Price,
                volume));
        }

        return list;
    }

    private static (double Price, DateTime Date) MonthBasePoint(IReadOnlyList<Bar> bars, DateTime lastDate)
    {
        var monthStart = new DateTime(lastDate.Year, lastDate.Month, 1);
        for (var i = bars.Count - 1; i >= 0; i--)
        {
            if (bars[i].Date < monthStart)
            {
                return (bars[i].Close, bars[i].Date);
            }
        }

        return (bars[0].Close, bars[0].Date);
    }
}

/// <summary>持仓计算的结果包：汇总快照 + 每只标的的日线（供盘中本地重算）。</summary>
/// <param name="Snapshot">组合快照。</param>
/// <param name="Series">按统一代码索引的日线序列。</param>
public sealed record PortfolioBuildResult(
    PortfolioSnapshot Snapshot,
    IReadOnlyDictionary<string, BarSeries> Series);
