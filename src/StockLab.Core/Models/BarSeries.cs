namespace StockLab.Core.Models;

/// <summary>
/// 一根日线 K 线。价格口径统一为「前复权」，成交量单位与原数据源一致。
/// </summary>
public readonly record struct Bar(DateTime Date, double Open, double High, double Low, double Close, double Volume)
{
    /// <summary>收盘是否高于开盘（中国市场习惯：红涨绿跌）。</summary>
    public bool IsUp => Close >= Open;

    /// <summary>当日振幅绝对值。</summary>
    public double Range => High - Low;

    public override string ToString() => $"{Date:yyyy-MM-dd} O:{Open:F3} H:{High:F3} L:{Low:F3} C:{Close:F3}";
}

/// <summary>某标的的一段日线序列。</summary>
public sealed class BarSeries
{
    public static readonly BarSeries Empty = new();

    /// <summary>标准化代码，如 sh510500 / sz000001。</summary>
    public string Symbol { get; init; } = string.Empty;

    /// <summary>标的名称，如「中证500ETF」。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>数据来源显示名，如「腾讯财经」。</summary>
    public string SourceName { get; init; } = string.Empty;

    /// <summary>是否为离线演示数据。</summary>
    public bool IsDemo { get; init; }

    public IReadOnlyList<Bar> Bars { get; init; } = Array.Empty<Bar>();

    public bool IsEmpty => Bars.Count == 0;

    public DateTime FirstDate => IsEmpty ? default : Bars[0].Date;

    public DateTime LastDate => IsEmpty ? default : Bars[^1].Date;

    /// <summary>取 [from, to] 区间内的切片（按日期闭区间）。</summary>
    public BarSeries Slice(DateTime from, DateTime to)
    {
        var list = new List<Bar>(Bars.Count);
        foreach (var b in Bars)
        {
            if (b.Date < from) continue;
            if (b.Date > to) break;
            list.Add(b);
        }

        return new BarSeries
        {
            Symbol = Symbol,
            Name = Name,
            SourceName = SourceName,
            IsDemo = IsDemo,
            Bars = list,
        };
    }

    /// <summary>二分查找指定日期的 K 线下标，找不到返回 -1。</summary>
    public int IndexOf(DateTime date)
    {
        var target = date.Date;
        int lo = 0, hi = Bars.Count - 1;
        while (lo <= hi)
        {
            var mid = (lo + hi) / 2;
            var midDate = Bars[mid].Date.Date;
            if (midDate == target) return mid;
            if (midDate < target) lo = mid + 1;
            else hi = mid - 1;
        }

        return -1;
    }

    /// <summary>找到不晚于日期的最近一根 K 线下标，找不到返回 -1。</summary>
    public int IndexAtOrBefore(DateTime date)
    {
        var target = date.Date;
        int lo = 0, hi = Bars.Count - 1, ans = -1;
        while (lo <= hi)
        {
            var mid = (lo + hi) / 2;
            if (Bars[mid].Date.Date <= target)
            {
                ans = mid;
                lo = mid + 1;
            }
            else
            {
                hi = mid - 1;
            }
        }

        return ans;
    }
}
