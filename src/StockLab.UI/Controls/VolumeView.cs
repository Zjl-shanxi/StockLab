// ********************************************
//  ClassName：       VolumeView.cs
//  CreateTime：      2026-11-30  23:32
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-01  14:36
//  UpdateAuthor：    DeepSeek
// ********************************************

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace StockLab.UI.Controls;

/// <summary>成交量序列（配合 <see cref="VolumeView"/> 使用）。</summary>
public sealed class VolumeBarSet
{
    /// <summary>每根成交量柱的数值（手）。</summary>
    public double[] Values { get; init; } = Array.Empty<double>();

    /// <summary>每根柱是否收阳（决定红 / 绿）。</summary>
    public bool[] Up { get; init; } = Array.Empty<bool>();

    /// <summary>5 日均量（可为空数组，为空则不画均量线）。</summary>
    public double?[] Avg5 { get; init; } = Array.Empty<double?>();

    /// <summary>左上角说明文字。</summary>
    public string Caption { get; init; } = "成交量";
}

/// <summary>
/// 轻量成交量柱状图：与 <see cref="ChartView"/> 上下叠放，共用同一批日线，不参与价格轴缩放。
/// 点数远多于像素时按步长抽样绘制，保证拖动窗口大小时依然顺滑。
/// </summary>
public sealed class VolumeView : Control
{
    /// <summary>数据模型。</summary>
    public static readonly StyledProperty<VolumeBarSet?> BarsProperty =
        AvaloniaProperty.Register<VolumeView, VolumeBarSet?>(nameof(Bars));

    private static readonly IBrush UpBrush = new SolidColorBrush(Color.Parse("#FF5C6C"), 0.85);

    private static readonly IBrush DownBrush = new SolidColorBrush(Color.Parse("#2BD9A0"), 0.85);

    private static readonly IBrush AvgPenBrush = new SolidColorBrush(Color.Parse("#F5A524"));

    private static readonly IBrush CaptionBrush = new SolidColorBrush(Color.Parse("#8A94A6"));

    private const double LeftPad = 8d;

    private const double RightPad = 8d;

    private const double TopPad = 6d;

    private const double BottomPad = 4d;

    static VolumeView()
    {
        AffectsRender<VolumeView>(BarsProperty);
    }

    public VolumeView()
    {
        ClipToBounds = true;
    }

    /// <summary>数据模型。</summary>
    public VolumeBarSet? Bars
    {
        get => GetValue(BarsProperty);
        set => SetValue(BarsProperty, value);
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        var bounds = Bounds;
        if (bounds.Width <= 4 || bounds.Height <= 4)
        {
            return;
        }

        var set = Bars;
        if (set is null || set.Values.Length == 0)
        {
            return;
        }

        var plot = new Rect(
            LeftPad,
            TopPad,
            Math.Max(2d, bounds.Width - LeftPad - RightPad),
            Math.Max(2d, bounds.Height - TopPad - BottomPad));

        var max = 0d;
        foreach (var value in set.Values)
        {
            if (value > max)
            {
                max = value;
            }
        }

        if (max <= 1e-9)
        {
            return;
        }

        var count = set.Values.Length;
        var slot = plot.Width / count;
        var barWidth = Math.Max(1d, slot * 0.62d);
        var stride = Math.Max(1, count / Math.Max(1, (int)(plot.Width / 3d)));

        for (var i = 0; i < count; i += stride)
        {
            var value = set.Values[i];
            if (value <= 1e-9)
            {
                continue;
            }

            var height = Math.Max(1d, value / max * plot.Height);
            var x = plot.X + i * slot + (slot - barWidth) / 2d;
            var isUp = i < set.Up.Length ? set.Up[i] : true;

            context.FillRectangle(isUp ? UpBrush : DownBrush, new Rect(x, plot.Bottom - height, barWidth, height));
        }

        if (set.Avg5.Length == count)
        {
            var geometry = new StreamGeometry();
            var started = false;

            using (var ctx = geometry.Open())
            {
                for (var i = 0; i < count; i += stride)
                {
                    if (set.Avg5[i] is not { } avg || avg <= 0)
                    {
                        continue;
                    }

                    var point = new Point(
                        plot.X + (i + 0.5d) * slot,
                        plot.Bottom - Math.Min(1d, avg / max) * plot.Height);

                    if (!started)
                    {
                        ctx.BeginFigure(point, false);
                        started = true;
                    }
                    else
                    {
                        ctx.LineTo(point);
                    }
                }

                if (started)
                {
                    ctx.EndFigure(false);
                }
            }

            if (started)
            {
                context.DrawGeometry(null, new Pen(AvgPenBrush, 1.2d), geometry);
            }
        }

        var caption = new FormattedText(
            "成交量 " + FormatVolume(max) + " (Max)",
            System.Globalization.CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            Typeface.Default,
            10d,
            CaptionBrush);

        context.DrawText(caption, new Point(plot.X, 0d));
    }

    private static string FormatVolume(double value) => value >= 1e8
        ? (value / 1e8).ToString("0.00") + "亿"
        : value >= 1e4
            ? (value / 1e4).ToString("0.0") + "万"
            : value.ToString("N0");
}
