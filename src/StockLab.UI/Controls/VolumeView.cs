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
        AffectsRender<VolumeView>(BarsProperty, ViewStartProperty, ViewEndProperty, CountHintProperty);
    }

    public VolumeView()
    {
        ClipToBounds = true;
    }

    /// <summary>数据模型。</summary>
    public static readonly StyledProperty<int> ViewStartProperty =
        AvaloniaProperty.Register<VolumeView, int>(nameof(ViewStart), -1);

    public static readonly StyledProperty<int> ViewEndProperty =
        AvaloniaProperty.Register<VolumeView, int>(nameof(ViewEnd), -1);

    public static readonly StyledProperty<int> CountHintProperty =
        AvaloniaProperty.Register<VolumeView, int>(nameof(CountHint), 0);

    /// <summary>K 线总根数（用于把区间按比例映射到量柱）。</summary>
    public int CountHint
    {
        get => GetValue(CountHintProperty);
        set => SetValue(CountHintProperty, value);
    }

    /// <summary>与 K 线同步的可见区间起点（-1 表示全部）。</summary>
    public int ViewStart
    {
        get => GetValue(ViewStartProperty);
        set => SetValue(ViewStartProperty, value);
    }

    /// <summary>与 K 线同步的可见区间终点（-1 表示全部）。</summary>
    public int ViewEnd
    {
        get => GetValue(ViewEndProperty);
        set => SetValue(ViewEndProperty, value);
    }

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

        // 只画 K 线当前可见区间内的量柱（与 ChartView 联动）
        var from = 0;
        var to = set.Values.Length;
        var vs = ViewStart;
        var ve = ViewEnd;
        if (vs >= 0 && ve > vs)
        {
            // 量柱数量可能与 K 线不同（例如少几根），按比例映射到量柱数组
            var scale = set.Values.Length / (double)Math.Max(1, CountHint);
            if (Math.Abs(scale - 1d) < 0.001d)
            {
                from = Math.Clamp(vs, 0, set.Values.Length);
                to = Math.Clamp(ve, from + 1, set.Values.Length);
            }
            else
            {
                from = Math.Clamp((int)Math.Round(vs * scale), 0, Math.Max(0, set.Values.Length - 1));
                to = Math.Clamp((int)Math.Round(ve * scale), from + 1, set.Values.Length);
            }
        }

        var max = 0d;
        for (var i = from; i < to; i++)
        {
            if (set.Values[i] > max)
            {
                max = set.Values[i];
            }
        }

        if (max <= 1e-9)
        {
            return;
        }

        var count = Math.Max(1, to - from);
        var slot = plot.Width / count;
        var barWidth = Math.Max(1d, slot * 0.62d);
        var stride = Math.Max(1, count / Math.Max(1, (int)(plot.Width / 3d)));

        for (var i = 0; i < count; i += stride)
        {
            var value = set.Values[from + i];
            if (value <= 1e-9)
            {
                continue;
            }

            var height = Math.Max(1d, value / max * plot.Height);
            var x = plot.X + i * slot + (slot - barWidth) / 2d;
            var isUp = from + i < set.Up.Length ? set.Up[from + i] : true;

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
                    if (from + i >= set.Avg5.Length || set.Avg5[from + i] is not { } avg || avg <= 0)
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
            Common.UiFont.Regular,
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
