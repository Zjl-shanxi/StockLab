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
using Avalonia.Platform;
using Avalonia.Styling;
using Avalonia.Threading;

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
        ["BrushBg"] = ("#070708", "#F9FAFB"),
        ["BrushBgElevated"] = ("#0D0E11", "#FFFFFF"),
        ["BrushPanel"] = ("#0D0E11", "#FFFFFF"),
        ["BrushPanelSoft"] = ("#15171C", "#F3F4F6"),
        ["BrushBorder"] = ("#252731", "#E5E7EB"),
        ["BrushBorderSoft"] = ("#1B1D24", "#EEF0F4"),
        ["BrushText"] = ("#FAFAFA", "#09090B"),
        ["BrushTextSecondary"] = ("#D4D4D8", "#3F3F46"),
        // 浅色主题的文字/语义色整体加深，保证 11px 小字在白底也达到 4.5:1 左右对比度。
        ["BrushTextMuted"] = ("#A1A1AA", "#52525B"),
        ["BrushAccent"] = ("#3B82F6", "#2563EB"),
        ["BrushAccentSoft"] = ("#172554", "#EFF6FF"),
        ["BrushUp"] = ("#FF5C6C", "#B91C1C"),
        ["BrushDown"] = ("#2BD9A0", "#0F766E"),
        ["BrushWarn"] = ("#FBBF24", "#B45309"),
        ["BrushViolet"] = ("#A855F7", "#9333EA"),
        ["TextControlBackground"] = ("#0D0E11", "#FFFFFF"),
        ["TextControlBackgroundPointerOver"] = ("#15171C", "#F3F4F6"),
        ["TextControlBackgroundFocused"] = ("#101217", "#FFFFFF"),
        ["TextControlBorderBrush"] = ("#252731", "#E5E7EB"),
        ["TextControlBorderBrushPointerOver"] = ("#393C48", "#D1D5DB"),
        ["TextControlForeground"] = ("#FAFAFA", "#09090B"),
        ["TextControlForegroundPointerOver"] = ("#FAFAFA", "#09090B"),
        ["TextControlForegroundFocused"] = ("#FFFFFF", "#09090B"),
        // 浅色输入框占位符也需 ≥4.5:1（旧 #A1A1AA 白底只有 2.56:1）。
        ["TextControlPlaceholderForeground"] = ("#71717A", "#71717A"),
        ["TextControlPlaceholderForegroundPointerOver"] = ("#8F8F98", "#52525B"),
        ["TextControlPlaceholderForegroundFocused"] = ("#8F8F98", "#52525B"),
        ["ComboBoxBackground"] = ("#0D0E11", "#FFFFFF"),
        ["ComboBoxBackgroundPointerOver"] = ("#15171C", "#F3F4F6"),
        ["ComboBoxBackgroundPressed"] = ("#191B21", "#E5E7EB"),
        ["ComboBoxBorderBrush"] = ("#252731", "#E5E7EB"),
        ["ComboBoxBorderBrushPointerOver"] = ("#393C48", "#D1D5DB"),
        ["ComboBoxForeground"] = ("#FAFAFA", "#09090B"),
        ["ComboBoxForegroundPointerOver"] = ("#FFFFFF", "#09090B"),
        ["ComboBoxForegroundPressed"] = ("#FFFFFF", "#09090B"),
        ["ComboBoxBorderBrushPressed"] = ("#3B82F6", "#2563EB"),
        ["ComboBoxDropDownBackground"] = ("#16171C", "#FFFFFF"),
        ["ComboBoxDropDownBorderBrush"] = ("#252731", "#E5E7EB"),
        ["ComboBoxDropDownForeground"] = ("#FAFAFA", "#09090B"),
        ["ComboBoxItemBackgroundPointerOver"] = ("#15171C", "#F3F4F6"),
        ["ComboBoxItemBackgroundSelected"] = ("#172554", "#EFF6FF"),
        ["ComboBoxItemBackgroundSelectedPointerOver"] = ("#1D3266", "#DBEAFE"),
        ["ComboBoxItemForeground"] = ("#FAFAFA", "#09090B"),
        ["ComboBoxItemForegroundSelected"] = ("#FFFFFF", "#09090B"),
        ["FlyoutPresenterBackground"] = ("#16171C", "#FFFFFF"),
        ["FlyoutPresenterBorderBrush"] = ("#252731", "#E5E7EB"),
        ["MenuFlyoutPresenterBackground"] = ("#16171C", "#FFFFFF"),
        ["MenuFlyoutPresenterBorderBrush"] = ("#252731", "#E5E7EB"),
        ["MenuFlyoutItemBackgroundPointerOver"] = ("#15171C", "#F3F4F6"),
        ["ListBoxItemBackgroundPointerOver"] = ("#15171C", "#F3F4F6"),
        ["ListBoxItemBackgroundSelected"] = ("#172554", "#EFF6FF"),
        ["BrushNavGlass"] = ("#FF0E1420", "#F2FFFFFF"),
        ["BrushNavGlassEdge"] = ("#3DFFFFFF", "#3317202E"),
        ["BrushNavPill"] = ("#384C8DFF", "#382F6BFF"),
    };

    private static readonly Dictionary<string, (string[] Dark, string[] Light)> Gradients = new(StringComparer.Ordinal)
    {
        ["BrushWindowBackdrop"] = (
            new[] { "#0B0D13", "#08090D", "#070708" },
            new[] { "#F9FAFB", "#F3F4F6", "#EEF0F4" }),
        ["BrushNavSheen"] = (
            new[] { "#1FFFFFFF", "#0AFFFFFF", "#00FFFFFF" },
            new[] { "#F2FFFFFF", "#80FFFFFF", "#00FFFFFF" }),
    };

    private static readonly List<Window> Windows = new();

    private static string _mode = System;

    private static bool _platformHooked;

    /// <summary>用户选择的原始主题模式：system / dark / light（与已解析的 Current 不同）。</summary>
    public static string Mode => _mode;

    /// <summary>当前主题（"dark" / "light"）。</summary>
    public static string Current { get; private set; } = Dark;

    /// <summary>当前是否黑夜主题。</summary>
    public static bool IsDark => Current == Dark;

    /// <summary>主题已实际应用（平台宿主用它同步系统状态栏图标明暗）。</summary>
    public static event EventHandler? ThemeChanged;

    /// <summary>应用主题（可重复调用，幂等）。</summary>
    /// <summary>跟随系统：由平台主题推断深浅色。</summary>
    public const string System = "system";

    /// <summary>把配置里的主题值解析成 dark / light（支持 system）。</summary>
    public static string Resolve(string? theme)
    {
        if (!string.IsNullOrWhiteSpace(theme) && !string.Equals(theme, System, StringComparison.OrdinalIgnoreCase))
        {
            return string.Equals(theme, Light, StringComparison.OrdinalIgnoreCase) ? Light : Dark;
        }

        try
        {
            var variant = Application.Current?.PlatformSettings?.GetColorValues().ThemeVariant;
            return variant == Avalonia.Platform.PlatformThemeVariant.Light ? Light : Dark;
        }
        catch
        {
            return Dark;
        }
    }

    public static void Apply(string? theme)
    {
        _mode = (theme ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            Light => Light,
            Dark => Dark,
            _ => System,
        };
        HookPlatformTheme();

        ApplyResolved(Resolve(_mode));
    }

    /// <summary>订阅系统深浅色变化：仅「跟随系统」时实时重算主题。</summary>
    private static void HookPlatformTheme()
    {
        if (_platformHooked)
        {
            return;
        }

        try
        {
            var settings = Application.Current?.PlatformSettings;
            if (settings is null)
            {
                return;
            }

            settings.ColorValuesChanged += OnColorValuesChanged;
            _platformHooked = true;
        }
        catch
        {
            // 无头或平台不支持时忽略，主题仍可通过手动切换生效。
        }
    }

    private static void OnColorValuesChanged(object? sender, PlatformColorValues e)
    {
        if (!string.Equals(_mode, System, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        // 平台事件可能来自非 UI 线程；统一切回 UI 线程重新应用。
        Dispatcher.UIThread.Post(() =>
        {
            if (string.Equals(_mode, System, StringComparison.OrdinalIgnoreCase))
            {
                ApplyResolved(Resolve(System));
            }
        });
    }

    private static void ApplyResolved(string resolved)
    {
        var dark = resolved != Light;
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

        ThemeChanged?.Invoke(null, EventArgs.Empty);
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
