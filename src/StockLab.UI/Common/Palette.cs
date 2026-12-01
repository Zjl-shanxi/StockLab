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
    public static readonly SolidColorBrush Text = new(Color.Parse("#E9EEF8"));

    public static readonly SolidColorBrush Secondary = new(Color.Parse("#97A4BA"));

    public static readonly SolidColorBrush Muted = new(Color.Parse("#63708A"));

    public static readonly SolidColorBrush Accent = new(Color.Parse("#4C8DFF"));

    /// <summary>强调色的浅背景，用于选中行 / 高亮块。</summary>
    public static readonly SolidColorBrush AccentSoft = new(Color.Parse("#16233A"));

    /// <summary>上涨 / 盈利（红）。</summary>
    public static readonly SolidColorBrush Up = new(Color.Parse("#FF5C6C"));

    /// <summary>下跌 / 亏损（绿）。</summary>
    public static readonly SolidColorBrush Down = new(Color.Parse("#2BD9A0"));

    public static readonly SolidColorBrush Warn = new(Color.Parse("#F5A524"));

    public static readonly SolidColorBrush Violet = new(Color.Parse("#9B6BFF"));

    /// <summary>当前是否黑夜主题。</summary>
    public static bool IsDark { get; private set; } = true;

    /// <summary>按正负返回涨跌色，0 返回常规文字色。</summary>
    public static IBrush Tone(double value) => value > 1e-12 ? Up : value < -1e-12 ? Down : Text;

    /// <summary>主题切换时刷新画刷颜色（已绑定的控件会自动跟着重绘）。</summary>
    public static void ApplyTheme(bool isDark)
    {
        IsDark = isDark;

        Text.Color = isDark ? Color.Parse("#E9EEF8") : Color.Parse("#17202E");
        Secondary.Color = isDark ? Color.Parse("#97A4BA") : Color.Parse("#55627A");
        Muted.Color = isDark ? Color.Parse("#63708A") : Color.Parse("#8494AC");
        Accent.Color = isDark ? Color.Parse("#4C8DFF") : Color.Parse("#2F6BFF");
        AccentSoft.Color = isDark ? Color.Parse("#16233A") : Color.Parse("#E7EFFF");
        Up.Color = isDark ? Color.Parse("#FF5C6C") : Color.Parse("#E5484D");
        Down.Color = isDark ? Color.Parse("#2BD9A0") : Color.Parse("#12A594");
        Warn.Color = isDark ? Color.Parse("#F5A524") : Color.Parse("#C77E10");
        Violet.Color = isDark ? Color.Parse("#9B6BFF") : Color.Parse("#7C5CFF");
    }
}
