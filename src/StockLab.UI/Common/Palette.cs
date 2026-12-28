// ********************************************
//  ClassName：       Palette.cs
//  CreateTime：      2026-11-30  17:42
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-01  09:52
//  UpdateAuthor：    DeepSeek
//  ********************************************

using Avalonia.Media;

namespace StockLab.UI.Common;

/// <summary>
/// 代码中直接使用的画刷集合（图表图例、KPI 涨跌色、表格单元格前景等）。
/// <para>
/// 这里是**可变的 SolidColorBrush**：切换白天 / 黑夜主题时只改 Color，
/// 已经绑定到界面的控件会自动重绘，不需要重建视图模型。
/// </para>
/// </summary>
public static class Palette
{
    public static readonly SolidColorBrush Text = new(Color.Parse("#FAFAFA"));

    public static readonly SolidColorBrush Secondary = new(Color.Parse("#D4D4D8"));

    public static readonly SolidColorBrush Muted = new(Color.Parse("#A1A1AA"));

    public static readonly SolidColorBrush Accent = new(Color.Parse("#3B82F6"));

    /// <summary>强调色的浅背景，用于选中行 / 高亮块。</summary>
    public static readonly SolidColorBrush AccentSoft = new(Color.Parse("#172554"));

    /// <summary>上涨 / 盈利（红）。</summary>
    public static readonly SolidColorBrush Up = new(Color.Parse("#FF5C6C"));

    /// <summary>下跌 / 亏损（绿）。</summary>
    public static readonly SolidColorBrush Down = new(Color.Parse("#2BD9A0"));

    public static readonly SolidColorBrush Warn = new(Color.Parse("#FBBF24"));

    public static readonly SolidColorBrush Violet = new(Color.Parse("#A855F7"));

    /// <summary>当前是否黑夜主题。</summary>
    public static bool IsDark { get; private set; } = true;

    /// <summary>按正负返回涨跌色，0 返回常规文字色。</summary>
    public static IBrush Tone(double value) => value > 1e-12 ? Up : value < -1e-12 ? Down : Text;

    /// <summary>主题切换时刷新画刷颜色（已绑定的控件会自动跟着重绘）。</summary>
    public static void ApplyTheme(bool isDark)
    {
        IsDark = isDark;

        Text.Color = isDark ? Color.Parse("#FAFAFA") : Color.Parse("#09090B");
        Secondary.Color = isDark ? Color.Parse("#D4D4D8") : Color.Parse("#3F3F46");
        Muted.Color = isDark ? Color.Parse("#A1A1AA") : Color.Parse("#71717A");
        Accent.Color = isDark ? Color.Parse("#3B82F6") : Color.Parse("#2563EB");
        AccentSoft.Color = isDark ? Color.Parse("#172554") : Color.Parse("#EFF6FF");
        Up.Color = isDark ? Color.Parse("#FF5C6C") : Color.Parse("#E5484D");
        Down.Color = isDark ? Color.Parse("#2BD9A0") : Color.Parse("#12A594");
        Warn.Color = isDark ? Color.Parse("#FBBF24") : Color.Parse("#F59E0B");
        Violet.Color = isDark ? Color.Parse("#A855F7") : Color.Parse("#9333EA");
    }
}
