// ********************************************
//  ClassName：       BarMerger.cs
//  CreateTime：      2026-12-02  17:30
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-02  17:34
//  UpdateAuthor：    DeepSeek
//  ********************************************

using StockLab.Core.Models;

namespace StockLab.Core.Services;

/// <summary>
/// 日线与实时行情的合并：日线源通常收盘后才补当天那根，
/// 盘中就用最新报价合成一根当日 K（含量），保证图上有今天。
/// </summary>
public static class BarMerger
{
    /// <summary>
    /// 若最后一根不是报价当天，则追加一根当日 K 线（幂等：同一天不会重复）。
    /// </summary>
    /// <param name="series">日线序列。</param>
    /// <param name="quote">最新报价。</param>
    /// <returns>可能追加过一根的新序列（不修改入参）。</returns>
    public static BarSeries AppendQuoteBarIfMissing(BarSeries? series, RealtimeQuote? quote)
    {
        if (series is null || quote is null || quote.Price <= 0 || series.Bars.Count == 0 || quote.Volume <= 0)
        {
            return series ?? BarSeries.Empty;
        }

        var last = series.Bars[^1];
        var day = quote.Time.Date;
        if (day <= last.Date)
        {
            return series;
        }

        var bars = new List<Bar>(series.Bars.Count + 1);
        bars.AddRange(series.Bars);
        bars.Add(new Bar(
            day,
            quote.Open > 0 ? quote.Open : last.Close,
            quote.High > 0 ? quote.High : quote.Price,
            quote.Low > 0 ? quote.Low : quote.Price,
            quote.Price,
            quote.Volume));

        return new BarSeries
        {
            Symbol = series.Symbol,
            Name = series.Name,
            SourceName = series.SourceName,
            IsDemo = series.IsDemo,
            Bars = bars,
        };
    }
}
