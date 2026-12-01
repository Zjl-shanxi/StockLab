// ********************************************
//  ClassName：       DemoBarSource.cs
//  CreateTime：      2026-11-30  16:34
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  16:40
//  UpdateAuthor：    DeepSeek
// ********************************************

using StockLab.Core.Models;

namespace StockLab.Core.Data;

/// <summary>
/// 离线演示数据源：用确定性随机游走生成"像真行情"的日线，保证断网时界面依然可用。
/// <para>
/// 生成规则：市场因子（带趋势/波动率切换）+ 个股自身噪声，个股与指数之间保持一定相关性，
/// 并每 240 个交易日模拟一次除权跳空，使偏离率走势具备真实数据的关键特征。
/// </para>
/// </summary>
public sealed class DemoBarSource : IBarSource
{
    private const int TotalTradingDays = 1400;

    private static readonly double[] Drifts = { -0.0008, -0.0003, 0.0001, 0.0005, 0.0008 };

    private static readonly double[] Vols = { 0.0075, 0.0105, 0.0155, 0.0210 };

    private static readonly Dictionary<string, string> KnownNames = new()
    {
        ["510500"] = "中证500ETF",
        ["510300"] = "沪深300ETF",
        ["512880"] = "证券ETF",
        ["588000"] = "科创50ETF",
        ["159915"] = "创业板ETF",
        ["600519"] = "贵州茅台",
        ["600900"] = "长江电力",
        ["300750"] = "宁德时代",
        ["000001"] = "平安银行",
        ["601318"] = "中国平安",
    };

    public string Name => "离线演示数据";

    public bool IsOffline => true;

    /// <inheritdoc />
    public Task<BarSeries> GetDailyBarsAsync(SymbolInfo symbol, DateTime from, DateTime to, CancellationToken cancellationToken = default)
    {
        var series = Build(symbol, to.Date);
        var slice = series.Bars
            .Where(b => b.Date >= from.Date && b.Date <= to.Date)
            .ToList();

        return Task.FromResult(new BarSeries
        {
            Symbol = symbol.TencentId,
            Name = ResolveName(symbol),
            SourceName = Name,
            IsDemo = true,
            Bars = slice,
        });
    }

    private static string ResolveName(SymbolInfo symbol)
    {
        if (symbol.IsIndex)
        {
            var index = IndexCatalog.All.FirstOrDefault(x => x.Code == symbol.Code);
            return index?.Name ?? $"演示指数 {symbol.Code}";
        }

        return KnownNames.TryGetValue(symbol.Code, out var name) ? name : $"演示标的 {symbol.Code}";
    }

    private static BarSeries Build(SymbolInfo symbol, DateTime end)
    {
        var dates = BuildTradingDays(end, TotalTradingDays);
        var count = dates.Count;

        var marketRet = BuildMarketReturns(count);
        var seed = Fnv1a(symbol.Code + symbol.Market);
        var rng = new XorShift(seed == 0 ? 0x9E3779B97F4A7C15UL : (ulong)seed);

        var isIndex = symbol.IsIndex;
        var level = isIndex
            ? 2400d + seed % 1600
            : 4d + seed % 16000 / 100d;

        var drift = isIndex ? 0.0002 : 0.00015;
        var vol = isIndex ? 0.0100 : 0.0150;
        var beta = isIndex ? 1.0 : 0.55;

        var bars = new List<Bar>(count);
        var prevClose = level;

        for (var i = 0; i < count; i++)
        {
            if (i > 0 && i % 130 == 0)
            {
                drift = Drifts[rng.Next(Drifts.Length)];
                vol = Vols[rng.Next(Vols.Length)];
            }

            var idio = Gaussian(ref rng) * vol * (isIndex ? 0.35 : 0.85);

            // 叠加一个中线周期项，让高低点围绕均线来回摆动，偏离率不会长期单边
            var cyclePeriod = isIndex ? 150d : 54d;
            var cycle = (isIndex ? 0.0022 : 0.0035) * Math.Sin(2d * Math.PI * i / cyclePeriod);

            var ret = drift + beta * marketRet[i] + idio + cycle;

            // 每 240 个交易日模拟一次分红除权跳空（仅个股）
            var exDividend = !isIndex && i > 0 && i % 240 == 0;

            var close = prevClose * Math.Exp(ret);
            if (exDividend)
            {
                close *= 0.988;
            }

            var open = prevClose * (1d + 0.25 * ret + Gaussian(ref rng) * 0.0035);
            var high = Math.Max(open, close) * (1d + Math.Abs(Gaussian(ref rng)) * 0.0045);
            var low = Math.Min(open, close) * (1d - Math.Abs(Gaussian(ref rng)) * 0.0045);

            var priceDigits = close < 10 ? 3 : 2;
            close = Math.Round(Math.Max(0.05, close), priceDigits);
            open = Math.Round(Math.Max(0.05, open), priceDigits);
            high = Math.Round(Math.Max(high, Math.Max(open, close)), priceDigits);
            low = Math.Round(Math.Max(0.05, Math.Min(low, Math.Min(open, close))), priceDigits);

            var volume = 3_000_000d + rng.NextDouble() * 40_000_000d;

            bars.Add(new Bar(dates[i], open, high, low, close, Math.Round(volume)));
            prevClose = close;
        }

        return new BarSeries
        {
            Symbol = symbol.TencentId,
            Name = ResolveName(symbol),
            SourceName = "离线演示数据",
            IsDemo = true,
            Bars = bars,
        };
    }

    /// <summary>构造市场因子：趋势与波动率分段切换，带轻微动量效应。</summary>
    private static double[] BuildMarketReturns(int count)
    {
        var rng = new XorShift(0x2545F4914F6CDD1DUL);
        var returns = new double[count];
        var drift = 0.0002;
        var vol = 0.0100;
        var momentum = 0d;

        for (var i = 0; i < count; i++)
        {
            if (i % 95 == 0)
            {
                drift = Drifts[rng.Next(Drifts.Length)];
                vol = Vols[rng.Next(Vols.Length)];
            }

            var shock = Gaussian(ref rng);
            momentum = 0.82 * momentum + 0.42 * shock;
            returns[i] = drift + vol * (0.78 * shock + 0.22 * momentum);
        }

        return returns;
    }

    private static List<DateTime> BuildTradingDays(DateTime end, int count)
    {
        var days = new List<DateTime>(count);
        var cursor = end.Date;
        while (days.Count < count)
        {
            if (cursor.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday))
            {
                days.Add(cursor);
            }

            cursor = cursor.AddDays(-1);
        }

        days.Reverse();
        return days;
    }

    /// <summary>
    /// 标准正态抽样（Box-Muller）。
    /// <para>注意必须按引用传入随机数发生器：<see cref="XorShift"/> 是结构体，
    /// 按值传递会复制内部状态，导致每次抽样都得到同一个数。</para>
    /// </summary>
    private static double Gaussian(ref XorShift rng)
    {
        var u1 = Math.Max(1e-12, rng.NextDouble());
        var u2 = rng.NextDouble();
        return Math.Sqrt(-2d * Math.Log(u1)) * Math.Cos(2d * Math.PI * u2);
    }

    private static int Fnv1a(string text)
    {
        var hash = 2166136261u;
        foreach (var c in text)
        {
            hash ^= c;
            hash *= 16777619u;
        }

        return (int)(hash & 0x7FFFFFFF);
    }

    /// <summary>XorShift64* 伪随机数发生器，保证同一代码始终生成同一份数据。</summary>
    private struct XorShift
    {
        private ulong _state;

        public XorShift(ulong seed) => _state = seed == 0 ? 0x9E3779B97F4A7C15UL : seed;

        public ulong NextULong()
        {
            var x = _state;
            x ^= x >> 12;
            x ^= x << 25;
            x ^= x >> 27;
            _state = x;
            return x * 2685821657736338717UL;
        }

        public double NextDouble() => (NextULong() >> 11) * (1.0 / 9007199254740992.0);

        public int Next(int max) => max <= 0 ? 0 : (int)(NextDouble() * max) % max;
    }
}
