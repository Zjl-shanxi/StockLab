// ********************************************
//  ClassName：       ChartBuilder.cs
//  CreateTime：      2026-11-30  17:34
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  17:40
//  UpdateAuthor：    DeepSeek
// ********************************************

using Avalonia.Media;
using StockLab.Core.Indicators;
using StockLab.Core.Models;
using StockLab.UI.Controls;

namespace StockLab.UI.Common;

/// <summary>
/// 把回测结果转换成图表模型。集中管理配色与坐标标签，避免视图模型里堆渲染细节。
/// </summary>
public static class ChartBuilder
{
    /// <summary>策略主色。</summary>
    public static readonly Color Accent = Color.Parse("#4C8DFF");

    /// <summary>上涨 / 买入色（中国市场习惯：红涨）。</summary>
    public static readonly Color Up = Color.Parse("#FF5C6C");

    /// <summary>下跌 / 卖出色。</summary>
    public static readonly Color Down = Color.Parse("#2BD9A0");

    /// <summary>均线色。</summary>
    public static readonly Color Ma = Color.Parse("#F5A524");

    /// <summary>基准指数色。</summary>
    public static readonly Color Violet = Color.Parse("#9B6BFF");

    /// <summary>个股持有色。</summary>
    public static readonly Color Muted = Color.Parse("#6B7A90");

    /// <summary>构建偏离率走势图：偏离率曲线 + 买卖阈值线 + 买卖区间色带 + 交易点。</summary>
    public static ChartModel BuildDeviation(BacktestResult result)
    {
        var request = result.Request;
        var deviations = result.Deviations;
        var model = new ChartModel
        {
            Points = BuildPoints(deviations.Select(d => d.Date).ToArray()),
            IsPercent = true,
            ValueFormat = "0.0",
            EmptyText = "运行回测后显示偏离率走势",
        };

        model.Bands.Add(new ChartBand { From = request.BuyDeviation, To = 0d, Color = Down });
        model.Bands.Add(new ChartBand { From = 0d, To = request.SellDeviation, Color = Up });

        model.Rules.Add(new ChartRule { Value = request.BuyDeviation, Color = Down, Label = $"买入 {request.BuyDeviation:0.#}%" });
        model.Rules.Add(new ChartRule { Value = request.SellDeviation, Color = Up, Label = $"卖出 {request.SellDeviation:0.#}%" });
        model.Rules.Add(new ChartRule { Value = 0d, Color = Muted });

        model.Series.Add(new ChartSeries
        {
            Name = "偏离率",
            Values = deviations.Select(d => (double?)d.Deviation).ToArray(),
            Color = Accent,
            Thickness = 1.8d,
            Fill = true,
        });

        var indexByDate = new Dictionary<DateTime, int>();
        for (var i = 0; i < deviations.Count; i++)
        {
            indexByDate[deviations[i].Date.Date] = i;
        }

        foreach (var trade in result.Trades)
        {
            if (indexByDate.TryGetValue(trade.EntryDate.Date, out var buyIndex))
            {
                model.Markers.Add(new ChartMarker
                {
                    Index = buyIndex,
                    Value = deviations[buyIndex].Deviation,
                    IsBuy = true,
                    Color = Up,
                });
            }

            if (!trade.IsOpen &&
                trade.ExitDate is { } exitDate &&
                indexByDate.TryGetValue(exitDate.Date, out var sellIndex))
            {
                model.Markers.Add(new ChartMarker
                {
                    Index = sellIndex,
                    Value = deviations[sellIndex].Deviation,
                    IsBuy = false,
                    Color = Down,
                });
            }
        }

        return model;
    }

    /// <summary>构建价格图：K 线 + 均线 + 买卖点。</summary>
    public static ChartModel BuildPrice(BacktestResult result)
    {
        var request = result.Request;
        var bars = result.Stock.Bars
            .Where(b => b.Date >= result.FirstDate && b.Date <= result.LastDate)
            .ToList();

        if (bars.Count == 0)
        {
            return new ChartModel { EmptyText = "运行回测后显示价格与均线" };
        }

        var ma = MovingAverage.Simple(bars, request.MaPeriod);

        var model = new ChartModel
        {
            Points = BuildPoints(bars.Select(b => b.Date).ToArray()),
            ValueFormat = "0.00",
            EmptyText = "运行回测后显示价格与均线",
            Candles = new CandleSet
            {
                Open = bars.Select(b => b.Open).ToArray(),
                High = bars.Select(b => b.High).ToArray(),
                Low = bars.Select(b => b.Low).ToArray(),
                Close = bars.Select(b => b.Close).ToArray(),
            },
        };

        model.Series.Add(new ChartSeries
        {
            Name = $"MA{request.MaPeriod}",
            Values = ma,
            Color = Ma,
            Thickness = 1.6d,
        });

        var indexByDate = new Dictionary<DateTime, int>();
        for (var i = 0; i < bars.Count; i++)
        {
            indexByDate[bars[i].Date.Date] = i;
        }

        foreach (var trade in result.Trades)
        {
            if (indexByDate.TryGetValue(trade.EntryDate.Date, out var buyIndex))
            {
                model.Markers.Add(new ChartMarker
                {
                    Index = buyIndex,
                    Value = bars[buyIndex].Low,
                    IsBuy = true,
                    Color = Up,
                });
            }

            if (!trade.IsOpen &&
                trade.ExitDate is { } exitDate &&
                indexByDate.TryGetValue(exitDate.Date, out var sellIndex))
            {
                model.Markers.Add(new ChartMarker
                {
                    Index = sellIndex,
                    Value = bars[sellIndex].High,
                    IsBuy = false,
                    Color = Down,
                });
            }
        }

        return model;
    }

    /// <summary>构建收益对比图：策略净值 / 基准净值 / 个股持有，均折算为累计收益率。</summary>
    public static ChartModel BuildEquity(BacktestResult result)
    {
        var equity = result.Equity;
        var model = new ChartModel
        {
            Points = BuildPoints(equity.Select(e => e.Date).ToArray()),
            IsPercent = true,
            ValueFormat = "0.0",
            EmptyText = "运行回测后显示收益对比",
        };

        model.Rules.Add(new ChartRule { Value = 0d, Color = Muted });

        model.Series.Add(new ChartSeries
        {
            Name = "策略净值",
            Values = equity.Select(e => (double?)((e.StrategyNav - 1d) * 100d)).ToArray(),
            Color = Accent,
            Thickness = 2d,
            Fill = true,
        });

        model.Series.Add(new ChartSeries
        {
            Name = "基准指数",
            Values = equity.Select(e => (double?)((e.BenchmarkNav - 1d) * 100d)).ToArray(),
            Color = Violet,
            Thickness = 1.6d,
        });

        model.Series.Add(new ChartSeries
        {
            Name = "个股持有",
            Values = equity.Select(e => (double?)((e.StockNav - 1d) * 100d)).ToArray(),
            Color = Muted,
            Thickness = 1.4d,
            Dashed = true,
        });

        return model;
    }

    // ==================== 持仓详情：K 线 + 多条均线 + 成交量 ====================

    /// <summary>多条均线配色（按选择顺序循环）。</summary>
    private static readonly Color[] MaColors =
    {
        Color.Parse("#F5A524"),
        Color.Parse("#4C8DFF"),
        Color.Parse("#9B6BFF"),
        Color.Parse("#2BD9A0"),
        Color.Parse("#FF5C6C"),
        Color.Parse("#22C3D6"),
    };

    /// <summary>
    /// 构建持仓详情 K 线：蜡烛图 + 若干条均线（5 / 10 / 20 / 60 可任选多条叠在一张图上）。
    /// </summary>
    /// <param name="bars">区间日线（已按区间裁剪）。</param>
    /// <param name="maPeriods">要叠加的均线周期。</param>
    /// <param name="title">标题，用于空状态文案。</param>
    public static ChartModel BuildKLine(IReadOnlyList<Bar> bars, IReadOnlyList<int> maPeriods, string? title = null)
    {
        if (bars.Count == 0)
        {
            return new ChartModel { EmptyText = title ?? "暂无 K 线数据" };
        }

        var model = new ChartModel
        {
            Points = BuildPoints(bars.Select(b => b.Date).ToArray()),
            ValueFormat = "0.00",
            EmptyText = title ?? "暂无 K 线数据",
            Candles = new CandleSet
            {
                Open = bars.Select(b => b.Open).ToArray(),
                High = bars.Select(b => b.High).ToArray(),
                Low = bars.Select(b => b.Low).ToArray(),
                Close = bars.Select(b => b.Close).ToArray(),
            },
        };

        var colorIndex = 0;
        foreach (var period in maPeriods)
        {
            if (period < 2 || period > bars.Count)
            {
                continue;
            }

            var values = MovingAverage.Simple(bars, period);
            model.Series.Add(new ChartSeries
            {
                Name = $"MA{period}",
                Values = values.ToArray(),
                Color = MaColors[colorIndex % MaColors.Length],
                Thickness = 1.4d,
            });

            colorIndex++;
        }

        return model;
    }

    /// <summary>构建成交量柱（红涨绿跌 + 5 日均量线）。</summary>
    public static VolumeBarSet BuildVolume(IReadOnlyList<Bar> bars)
    {
        if (bars.Count == 0)
        {
            return new VolumeBarSet();
        }

        var volumes = bars.Select(b => b.Volume).ToArray();
        var avg5 = new double?[bars.Count];

        for (var i = 4; i < bars.Count; i++)
        {
            var sum = 0d;
            for (var j = i - 4; j <= i; j++)
            {
                sum += volumes[j];
            }

            avg5[i] = sum / 5d;
        }

        return new VolumeBarSet
        {
            Values = volumes,
            Up = bars.Select(b => b.Close >= b.Open).ToArray(),
            Avg5 = avg5,
            Caption = "成交量",
        };
    }

    private static ChartPoint[] BuildPoints(IReadOnlyList<DateTime> dates)
    {
        var byMonth = dates.Count > 1 && (dates[^1] - dates[0]).TotalDays > 150d;
        var points = new ChartPoint[dates.Count];
        for (var i = 0; i < dates.Count; i++)
        {
            points[i] = new ChartPoint(dates[i], Format.ShortDate(dates[i], byMonth));
        }

        return points;
    }
}
