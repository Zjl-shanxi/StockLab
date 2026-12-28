using Avalonia.Media;

namespace StockLab.UI.Common;

/// <summary>
/// 代码里绘制文字（图表刻度、图例、成交量标注）用的字体。
/// 安卓上必须用随包分发的 Noto Sans SC，否则中文会渲染成方框。
/// </summary>
public static class UiFont
{
    private static readonly FontFamily Cjk =
        new("avares://StockLab.UI/Assets/Fonts#Noto Sans SC");

    /// <summary>当前平台的绘制字体。</summary>
    public static FontFamily Family { get; } =
        OperatingSystem.IsAndroid() || OperatingSystem.IsBrowser() || OperatingSystem.IsIOS()
            ? Cjk
            : new FontFamily("Microsoft YaHei UI, PingFang SC, Segoe UI, sans-serif");

    /// <summary>常规字重。</summary>
    public static Typeface Regular { get; } = new(Family);

    /// <summary>加粗。</summary>
    public static Typeface Bold { get; } = new(Family, FontStyle.Normal, FontWeight.SemiBold);
}
