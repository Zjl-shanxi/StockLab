using Avalonia.Media;
using StockLab.Core.Services;
using StockLab.UI.Common;

namespace StockLab.UI.ViewModels;

/// <summary>因子诊断表的一行（已格式化的文本 + 涨跌 / 提示色）。</summary>
public sealed class FactorRowVm
{
    public string Symbol { get; init; } = string.Empty;

    public string Name { get; init; } = string.Empty;

    public string WeightText { get; init; } = "—";

    public string Return60Text { get; init; } = "—";

    public string Rs60Text { get; init; } = "—";

    public string TrendText { get; init; } = "—";

    public string MacdText { get; init; } = "—";

    public IBrush MacdBrush { get; init; } = Palette.Muted;

    public string RsiText { get; init; } = "—";

    public IBrush RsiBrush { get; init; } = Palette.Muted;

    public string AdxText { get; init; } = "—";

    public IBrush AdxBrush { get; init; } = Palette.Muted;

    public string Vol60Text { get; init; } = "—";

    public string VolumeRatioText { get; init; } = "—";

    public string AtrText { get; init; } = "—";

    public string SharpeText { get; init; } = "—";

    public string MaxDrawdownText { get; init; } = "—";

    public string RiskContributionText { get; init; } = "—";

    public string ScoreText { get; init; } = "—";

    public IBrush ReturnBrush { get; init; } = Palette.Muted;

    public IBrush RsBrush { get; init; } = Palette.Muted;

    public IBrush TrendBrush { get; init; } = Palette.Muted;

    public IBrush DrawdownBrush { get; init; } = Palette.Muted;

    public IBrush RiskBrush { get; init; } = Palette.Secondary;

    public IBrush ScoreBrush { get; init; } = Palette.Muted;

    public static FactorRowVm From(HoldingFactor factor) => new()
    {
        Symbol = factor.Symbol,
        Name = factor.Name.Length > 0 ? factor.Name : factor.Symbol,
        WeightText = $"{factor.Weight:0.0}%",
        Return60Text = Pct(factor.Return60),
        Rs60Text = Pct(factor.Rs60),
        TrendText = factor.TrendText,
        MacdText = factor.MacdHistogram is { } macd
            ? macd.ToString("+0.000;-0.000;0.000", System.Globalization.CultureInfo.InvariantCulture)
            : "—",
        MacdBrush = factor.MacdHistogram is { } macdValue ? Palette.Tone(macdValue) : Palette.Muted,
        RsiText = factor.Rsi14 is { } rsi ? $"{rsi:0.0}" : "—",
        RsiBrush = factor.Rsi14 is { } rsiValue ? Palette.Tone(rsiValue - 50d) : Palette.Muted,
        AdxText = factor.Adx14 is { } adx ? $"{adx:0.0}" : "—",
        AdxBrush = factor.Adx14 is { } adxValue && adxValue >= 25d ? Palette.Accent : Palette.Muted,
        Vol60Text = factor.Vol60 is { } vol ? $"{vol:0.0}%" : "—",
        VolumeRatioText = factor.VolumeRatio is { } vr ? $"{vr:0.00}" : "—",
        AtrText = factor.AtrPercent is { } atr ? $"{atr:0.0}%" : "—",
        SharpeText = factor.Sharpe60 is { } sharpe ? $"{sharpe:0.00}" : "—",
        MaxDrawdownText = Pct(factor.MaxDrawdown),
        RiskContributionText = factor.RiskContribution is { } rc ? $"{rc:0.0}%" : "—",
        ScoreText = factor.CompositeScore is { } score ? $"{score:0.0}" : "—",
        ReturnBrush = factor.Return60 is { } r ? Palette.Tone(r) : Palette.Muted,
        RsBrush = factor.Rs60 is { } rs ? Palette.Tone(rs) : Palette.Muted,
        TrendBrush = factor.TrendScore switch
        {
            >= 2 => Palette.Up,
            1 => Palette.Muted,
            <= 0 => Palette.Down,
            _ => Palette.Muted,
        },
        DrawdownBrush = factor.MaxDrawdown is { } dd && dd < -1e-12 ? Palette.Down : Palette.Muted,
        RiskBrush = factor.RiskContribution is { } risk && risk >= 50d ? Palette.Warn : Palette.Secondary,
        ScoreBrush = factor.CompositeScore is { } s && s >= 50d ? Palette.Accent : Palette.Muted,
    };

    private static string Pct(double? value)
        => value is { } v
            ? v.ToString("+0.00;-0.00;0.00", System.Globalization.CultureInfo.InvariantCulture) + "%"
            : "—";
}
