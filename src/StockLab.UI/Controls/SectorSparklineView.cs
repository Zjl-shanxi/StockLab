using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace StockLab.UI.Controls;

/// <summary>迷你收盘价走势线（带淡色面积填充），用于板块列表与详情。</summary>
public sealed class SectorSparklineView : Control
{
    public static readonly StyledProperty<IReadOnlyList<double>?> ValuesProperty =
        AvaloniaProperty.Register<SectorSparklineView, IReadOnlyList<double>?>(nameof(Values));

    public static readonly StyledProperty<IBrush?> LineBrushProperty =
        AvaloniaProperty.Register<SectorSparklineView, IBrush?>(nameof(LineBrush));

    public static readonly StyledProperty<double> StrokeThicknessProperty =
        AvaloniaProperty.Register<SectorSparklineView, double>(nameof(StrokeThickness), 1.6d);

    static SectorSparklineView()
    {
        AffectsRender<SectorSparklineView>(ValuesProperty, LineBrushProperty, StrokeThicknessProperty);
    }

    public SectorSparklineView()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
    }

    public IReadOnlyList<double>? Values
    {
        get => GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public IBrush? LineBrush
    {
        get => GetValue(LineBrushProperty);
        set => SetValue(LineBrushProperty, value);
    }

    public double StrokeThickness
    {
        get => GetValue(StrokeThicknessProperty);
        set => SetValue(StrokeThicknessProperty, value);
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        var values = Values;
        var width = Bounds.Width;
        var height = Bounds.Height;
        if (values is null || values.Count < 2 || width < 4d || height < 4d)
        {
            return;
        }

        var min = double.MaxValue;
        var max = double.MinValue;
        foreach (var value in values)
        {
            if (!double.IsFinite(value)) continue;
            if (value < min) min = value;
            if (value > max) max = value;
        }

        if (!double.IsFinite(min) || !double.IsFinite(max)) return;
        var range = max - min;
        if (range <= 1e-12d) range = 1d;

        var brush = LineBrush ?? Brushes.DodgerBlue;
        var padding = Math.Max(2d, (float)StrokeThickness);
        var plotWidth = Math.Max(1d, width - padding * 2d);
        var plotHeight = Math.Max(1d, height - padding * 2d);
        var step = plotWidth / (values.Count - 1);
        var points = new Point[values.Count];
        for (var i = 0; i < values.Count; i++)
        {
            var value = double.IsFinite(values[i]) ? values[i] : min;
            var x = padding + i * step;
            var y = padding + (1d - (value - min) / range) * plotHeight;
            points[i] = new Point(x, y);
        }

        var area = new StreamGeometry();
        using (var ctx = area.Open())
        {
            ctx.BeginFigure(new Point(points[0].X, height), true);
            ctx.LineTo(points[0]);
            for (var i = 1; i < points.Length; i++) ctx.LineTo(points[i]);
            ctx.LineTo(new Point(points[^1].X, height));
            ctx.EndFigure(true);
        }

        if (brush is ISolidColorBrush solid)
        {
            context.DrawGeometry(new SolidColorBrush(solid.Color, 0.12d), null, area);
        }

        var line = new StreamGeometry();
        using (var ctx = line.Open())
        {
            ctx.BeginFigure(points[0], false);
            for (var i = 1; i < points.Length; i++) ctx.LineTo(points[i]);
            ctx.EndFigure(false);
        }

        var pen = new Pen(brush, StrokeThickness, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        context.DrawGeometry(null, pen, line);
        context.DrawEllipse(brush, null, points[^1], 2.2d, 2.2d);
    }
}
