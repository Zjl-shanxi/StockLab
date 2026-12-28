// ********************************************
//  ClassName：       EquityCurveView.cs
//  CreateTime：      2026-12-04  16:55
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-04  16:58
//  UpdateAuthor：    DeepSeek
//  ********************************************

using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using StockLab.Core.Services;

namespace StockLab.UI.Controls;

/// <summary>
/// 组合净值曲线：一条账户净值 + 一条基准（虚线），带首末标注。
/// 轻量自绘，不引入额外图表依赖，触摸/缩放不需要交互状态。
/// </summary>
public sealed class EquityCurveView : Control
{
    /// <summary>曲线数据。</summary>
    public static readonly StyledProperty<IReadOnlyList<NavPoint>?> PointsProperty =
        AvaloniaProperty.Register<EquityCurveView, IReadOnlyList<NavPoint>?>(nameof(Points));

    /// <summary>账户曲线颜色。</summary>
    public static readonly StyledProperty<IBrush> LineBrushProperty =
        AvaloniaProperty.Register<EquityCurveView, IBrush>(nameof(LineBrush), Brushes.Orange);

    /// <summary>基准曲线颜色。</summary>
    public static readonly StyledProperty<IBrush> BenchmarkBrushProperty =
        AvaloniaProperty.Register<EquityCurveView, IBrush>(nameof(BenchmarkBrush), Brushes.Gray);

    /// <summary>网格与文字颜色。</summary>
    public static readonly StyledProperty<IBrush> GridBrushProperty =
        AvaloniaProperty.Register<EquityCurveView, IBrush>(nameof(GridBrush), Brushes.DimGray);

    static EquityCurveView()
    {
        AffectsRender<EquityCurveView>(PointsProperty, LineBrushProperty, BenchmarkBrushProperty, GridBrushProperty);
    }

    /// <summary>曲线数据。</summary>
    public IReadOnlyList<NavPoint>? Points
    {
        get => GetValue(PointsProperty);
        set => SetValue(PointsProperty, value);
    }

    /// <summary>账户曲线颜色。</summary>
    public IBrush LineBrush
    {
        get => GetValue(LineBrushProperty);
        set => SetValue(LineBrushProperty, value);
    }

    /// <summary>基准曲线颜色。</summary>
    public IBrush BenchmarkBrush
    {
        get => GetValue(BenchmarkBrushProperty);
        set => SetValue(BenchmarkBrushProperty, value);
    }

    /// <summary>网格与文字颜色。</summary>
    public IBrush GridBrush
    {
        get => GetValue(GridBrushProperty);
        set => SetValue(GridBrushProperty, value);
    }

    /// <inheritdoc />
    public override void Render(DrawingContext context)
    {
        var bounds = new Rect(Bounds.Size);
        if (bounds.Width < 40 || bounds.Height < 30)
        {
            return;
        }

        var points = Points;
        if (points is null || points.Count < 2)
        {
            return;
        }

        // 计算纵轴范围（账户与基准取共同区间）
        var min = points.Min(p => Math.Min(p.Normalized, p.BenchmarkNormalized));
        var max = points.Max(p => Math.Max(p.Normalized, p.BenchmarkNormalized));
        if (max - min < 1e-6)
        {
            max = min + 0.01;
        }

        var padTop = 12d;
        var padBottom = 16d;
        var padLeft = 6d;
        var padRight = 6d;

        double X(int index) => padLeft + (bounds.Width - padLeft - padRight) * index / (points.Count - 1);

        double Y(double value) => padTop + (bounds.Height - padTop - padBottom) * (1 - (value - min) / (max - min));

        // 三条水平虚线
        var gridPen = new Pen(GridBrush, 0.6, new DashStyle(new double[] { 2, 3 }, 0));
        for (var i = 0; i <= 2; i++)
        {
            var y = padTop + (bounds.Height - padTop - padBottom) * i / 2d;
            context.DrawLine(gridPen, new Point(padLeft, y), new Point(bounds.Width - padRight, y));
        }

        // 基准（虚线）
        var benchGeometry = new StreamGeometry();
        using (var ctx = benchGeometry.Open())
        {
            ctx.BeginFigure(new Point(X(0), Y(points[0].BenchmarkNormalized)), false);
            for (var i = 1; i < points.Count; i++)
            {
                ctx.LineTo(new Point(X(i), Y(points[i].BenchmarkNormalized)));
            }
        }

        context.DrawGeometry(null, new Pen(BenchmarkBrush, 1.1, new DashStyle(new double[] { 4, 3 }, 0)), benchGeometry);

        // 账户净值（填充 + 实线）
        var area = new StreamGeometry();
        using (var ctx = area.Open())
        {
            ctx.BeginFigure(new Point(X(0), Y(points[0].Normalized)), true);
            for (var i = 1; i < points.Count; i++)
            {
                ctx.LineTo(new Point(X(i), Y(points[i].Normalized)));
            }

            ctx.LineTo(new Point(X(points.Count - 1), bounds.Height - padBottom));
            ctx.LineTo(new Point(X(0), bounds.Height - padBottom));
            ctx.EndFigure(true);
        }

        if (LineBrush is ISolidColorBrush solid)
        {
            var fill = new SolidColorBrush(solid.Color, 0.16);
            context.DrawGeometry(fill, null, area);
        }

        var line = new StreamGeometry();
        using (var ctx = line.Open())
        {
            ctx.BeginFigure(new Point(X(0), Y(points[0].Normalized)), false);
            for (var i = 1; i < points.Count; i++)
            {
                ctx.LineTo(new Point(X(i), Y(points[i].Normalized)));
            }
        }

        context.DrawGeometry(null, new Pen(LineBrush, 1.6), line);

        // 首末日期
        var typeface = Common.UiFont.Regular;
        var last = points[^1];
        var startText = new FormattedText(points[0].Date.ToString("MM-dd"), System.Globalization.CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight, typeface, 9, GridBrush);
        var endText = new FormattedText(last.Date.ToString("MM-dd"), System.Globalization.CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight, typeface, 9, GridBrush);

        context.DrawText(startText, new Point(padLeft, bounds.Height - padBottom + 3));
        context.DrawText(endText, new Point(bounds.Width - padRight - endText.Width, bounds.Height - padBottom + 3));
    }
}
