// ********************************************
//  ClassName：       ThemeManager.cs
//  CreateTime：      2026-12-01  09:32
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-01  10:18
//  UpdateAuthor：    DeepSeek
// ********************************************

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;

namespace StockLab.UI.Common;

/// <summary>
/// 白天 / 黑夜主题切换。
/// <para>
/// 直接在 <see cref="Application.Resources"/> 里**改写画刷实例的 Color**（不动样式表、不在运行时加载 XAML），
/// 资源变更会通知所有 DynamicResource 绑定立即重绘；同时同步 Fluent 变体、代码画刷与 Windows 标题栏。
/// </para>
/// </summary>
public static class ThemeManager
{
    public const string Dark = "dark";

    public const string Light = "light";

    private static readonly Dictionary<string, (string Dark, string Light)> Colors = new(StringComparer.Ordinal)
    {
        ["BrushBg"] = ("#080B11", "#F6F8FC"),
        ["BrushBgElevated"] = ("#0B0F17", "#FFFFFF"),
        ["BrushPanel"] = ("#111621", "#FFFFFF"),
        ["BrushPanelSoft"] = ("#161C28", "#F1F4FA"),
        ["BrushBorder"] = ("#232C3B", "#D9E1EC"),
        ["BrushBorderSoft"] = ("#1A2230", "#E7ECF4"),
        ["BrushText"] = ("#E9EEF8", "#17202E"),
        ["BrushTextSecondary"] = ("#97A4BA", "#55627A"),
        ["BrushTextMuted"] = ("#63708A", "#8494AC"),
        ["BrushAccent"] = ("#4C8DFF", "#2F6BFF"),
        ["BrushAccentSoft"] = ("#16233A", "#E7EFFF"),
        ["BrushUp"] = ("#FF5C6C", "#E5484D"),
        ["BrushDown"] = ("#2BD9A0", "#12A594"),
        ["BrushWarn"] = ("#F5A524", "#C77E10"),
        ["BrushViolet"] = ("#9B6BFF", "#7C5CFF"),
        ["TextControlBackground"] = ("#0D121B", "#FFFFFF"),
        ["TextControlBackgroundPointerOver"] = ("#111824", "#F7F9FD"),
        ["TextControlBackgroundFocused"] = ("#0F1622", "#FBFCFE"),
        ["TextControlBorderBrush"] = ("#243043", "#D9E1EC"),
        ["TextControlBorderBrushPointerOver"] = ("#2E3C54", "#C3CEDE"),
        ["TextControlForeground"] = ("#E9EEF8", "#17202E"),
        ["TextControlForegroundPointerOver"] = ("#E9EEF8", "#17202E"),
        ["TextControlForegroundFocused"] = ("#FFFFFF", "#17202E"),
        ["TextControlPlaceholderForeground"] = ("#5A6680", "#96A2B6"),
        ["TextControlPlaceholderForegroundPointerOver"] = ("#6A7690", "#7D8BA1"),
        ["TextControlPlaceholderForegroundFocused"] = ("#6A7690", "#7D8BA1"),
        ["ComboBoxBackground"] = ("#0D121B", "#FFFFFF"),
        ["ComboBoxBackgroundPointerOver"] = ("#111824", "#F7F9FD"),
        ["ComboBoxBackgroundPressed"] = ("#131B27", "#EAF0F8"),
        ["ComboBoxBorderBrush"] = ("#243043", "#D9E1EC"),
        ["ComboBoxBorderBrushPointerOver"] = ("#2E3C54", "#C3CEDE"),
        ["ComboBoxForeground"] = ("#E9EEF8", "#17202E"),
        ["ComboBoxForegroundPointerOver"] = ("#FFFFFF", "#17202E"),
        ["ComboBoxForegroundPressed"] = ("#FFFFFF", "#17202E"),
        ["ComboBoxBorderBrushPressed"] = ("#4C8DFF", "#2F6BFF"),
        ["ComboBoxDropDownBackground"] = ("#141A25", "#FFFFFF"),
        ["ComboBoxDropDownBorderBrush"] = ("#2A3446", "#D9E1EC"),
        ["ComboBoxDropDownForeground"] = ("#E9EEF8", "#17202E"),
        ["ComboBoxItemBackgroundPointerOver"] = ("#1B2230", "#F1F4FA"),
        ["ComboBoxItemBackgroundSelected"] = ("#16233A", "#E7EFFF"),
        ["ComboBoxItemBackgroundSelectedPointerOver"] = ("#1B2740", "#DCE8FF"),
        ["ComboBoxItemForeground"] = ("#E9EEF8", "#17202E"),
        ["ComboBoxItemForegroundSelected"] = ("#FFFFFF", "#17202E"),
        ["FlyoutPresenterBackground"] = ("#12161F", "#FFFFFF"),
        ["FlyoutPresenterBorderBrush"] = ("#232C3B", "#D9E1EC"),
        ["MenuFlyoutPresenterBackground"] = ("#12161F", "#FFFFFF"),
        ["MenuFlyoutPresenterBorderBrush"] = ("#232C3B", "#D9E1EC"),
        ["MenuFlyoutItemBackgroundPointerOver"] = ("#1B2230", "#F1F4FA"),
        ["ListBoxItemBackgroundPointerOver"] = ("#1B2230", "#F1F4FA"),
        ["ListBoxItemBackgroundSelected"] = ("#16233A", "#E7EFFF"),
    };

    private static readonly Dictionary<string, (string[] Dark, string[] Light)> Gradients = new(StringComparer.Ordinal)
    {
        ["BrushWindowBackdrop"] = (
            new[] { "#0C121C", "#090D14", "#070A10" },
            new[] { "#F7F9FD", "#F1F5FB", "#EDF1F8" }),
    };

    private static readonly List<Window> Windows = new();

    /// <summary>当前主题（"dark" / "light"）。</summary>
    public static string Current { get; private set; } = Dark;

    /// <summary>当前是否黑夜主题。</summary>
    public static bool IsDark => Current == Dark;

    /// <summary>应用主题（可重复调用，幂等）。</summary>
    public static void Apply(string? theme)
    {
        var dark = !string.Equals(theme, Light, StringComparison.OrdinalIgnoreCase);
        Current = dark ? Dark : Light;

        if (Application.Current is { } app)
        {
            var resources = app.Resources;

            foreach (var (key, pair) in Colors)
            {
                if (resources.TryGetResource(key, app.ActualThemeVariant, out var value)
                    && value is SolidColorBrush brush)
                {
                    brush.Color = Color.Parse(dark ? pair.Dark : pair.Light);
                }
            }

            foreach (var (key, pair) in Gradients)
            {
                if (resources.TryGetResource(key, app.ActualThemeVariant, out var value)
                    && value is LinearGradientBrush gradient)
                {
                    var stops = dark ? pair.Dark : pair.Light;
                    for (var i = 0; i < gradient.GradientStops.Count && i < stops.Length; i++)
                    {
                        gradient.GradientStops[i].Color = Color.Parse(stops[i]);
                    }
                }
            }

            app.RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light;
        }

        // 代码里的画刷（KPI、表格单元格、图例）同步换色
        Palette.ApplyTheme(dark);

        // 已打开的窗口：标题栏与窗口背景一起跟随
        for (var i = Windows.Count - 1; i >= 0; i--)
        {
            if (Windows[i] is { } window)
            {
                WindowChrome.ApplyTheme(window, dark);
            }
            else
            {
                Windows.RemoveAt(i);
            }
        }
    }

    /// <summary>登记窗口，主题切换时同步标题栏。</summary>
    public static void Track(Window window)
    {
        if (!Windows.Contains(window))
        {
            Windows.Add(window);
            window.Closed += (_, _) => Windows.Remove(window);
        }

        WindowChrome.ApplyTheme(window, IsDark);
    }

    /// <summary>在白天 / 黑夜之间切换，返回切换后的主题。</summary>
    public static string Toggle()
    {
        var next = IsDark ? Light : Dark;
        Apply(next);
        return next;
    }
}
