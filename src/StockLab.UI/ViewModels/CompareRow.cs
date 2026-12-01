// ********************************************
//  ClassName：       CompareRow.cs
//  CreateTime：      2026-11-30  21:02
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  21:06
//  UpdateAuthor：    DeepSeek
// ********************************************

using Avalonia.Media;
using StockLab.Core.Services;
using StockLab.UI.Common;

namespace StockLab.UI.ViewModels;

/// <summary>
/// 多标的对比表中的一行：同一套参数下，各标的的偏离率与收益表现。
/// </summary>
public sealed class CompareRow
{
    public string Symbol { get; init; } = string.Empty;

    public string ShortCode => Symbol.Length > 2 ? Symbol[2..].ToUpperInvariant() : Symbol.ToUpperInvariant();

    public string Name { get; init; } = string.Empty;

    public string CurrentDeviation { get; init; } = "—";

    public string DeviationRange { get; init; } = "—";

    public string StrategyReturn { get; init; } = "—";

    public string BenchmarkReturn { get; init; } = "—";

    public string ExcessReturn { get; init; } = "—";

    public string Trades { get; init; } = "—";

    public string WinRate { get; init; } = "—";

    public string MaxDrawdown { get; init; } = "—";

    public IBrush StrategyBrush { get; init; } = Palette.Text;

    public IBrush BenchmarkBrush { get; init; } = Palette.Text;

    public IBrush ExcessBrush { get; init; } = Palette.Text;

    public IBrush DrawdownBrush { get; init; } = Palette.Up;

    /// <summary>策略收益原始值，用于汇总与后续排序。</summary>
    public double StrategyValue { get; init; }

    /// <summary>超额收益原始值。</summary>
    public double ExcessValue { get; init; }

    /// <summary>取数或回测失败时的提示。</summary>
    public string? Error { get; init; }

    public bool HasError => !string.IsNullOrEmpty(Error);

    /// <summary>由一次成功的回测结果构建对比行。</summary>
    public static CompareRow From(BacktestOutcome outcome)
    {
        var result = outcome.Result;
        var metrics = result.Metrics;
        var stats = result.DeviationStats;
        var stock = result.Stock;

        return new CompareRow
        {
            Symbol = stock.Symbol,
            Name = string.IsNullOrWhiteSpace(stock.Name) ? stock.Symbol : stock.Name,
            CurrentDeviation = Format.Deviation(stats.Current),
            DeviationRange = $"{Format.Deviation(stats.Max)} / {Format.Deviation(stats.Min)}",
            StrategyReturn = Format.Percent(metrics.StrategyReturn),
            BenchmarkReturn = Format.Percent(metrics.BenchmarkReturn),
            ExcessReturn = Format.Percent(metrics.ExcessReturn),
            Trades = metrics.TradeCount.ToString(),
            WinRate = Format.PercentPlain(metrics.WinRate, 0),
            MaxDrawdown = Format.Percent(metrics.MaxDrawdown),
            StrategyBrush = Palette.Tone(metrics.StrategyReturn),
            BenchmarkBrush = Palette.Tone(metrics.BenchmarkReturn),
            ExcessBrush = Palette.Tone(metrics.ExcessReturn),
            DrawdownBrush = Palette.Up,
            StrategyValue = metrics.StrategyReturn,
            ExcessValue = metrics.ExcessReturn,
        };
    }

    /// <summary>取数失败时构建的错误行。</summary>
    public static CompareRow FromError(WatchlistItem item, string message) => new()
    {
        Symbol = item.Symbol,
        Name = item.DisplayName,
        Error = message,
    };
}
