// ********************************************
//  ClassName：       ChartView.cs
//  CreateTime：      2026-11-30  17:12
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  17:26
//  UpdateAuthor：    DeepSeek
// ********************************************

using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using StockLab.UI.Common;

namespace StockLab.UI.Controls;

/// <summary>
/// 自绘金融图表：支持 K 线、折线、面积、色带、阈值线、买卖点与十字光标提示。
/// <para>不依赖任何第三方图表库，因此桌面、浏览器(WASM)与 Android 共用同一套渲染代码。</para>
/// </summary>
public class ChartView : Control
{
    public static readonly StyledProperty<ChartModel?> ModelProperty =
        AvaloniaProperty.Register<ChartView, ChartModel?>(nameof(Model));

    public static readonly StyledProperty<IBrush?> BackgroundProperty =
        AvaloniaProperty.Register<ChartView, IBrush?>(nameof(Background));

    private const double LeftPad = 54d;

    private const double RightPad = 14d;

    private const double TopPad = 12d;

    private const double BottomPad = 26d;

    // 画布文字用随包分发的 Noto Sans SC：Android 系统字体缺中文粗体/部分字，会渲染成方框
    private static readonly Typeface LabelTypeface =
        new(Common.UiFont.Family);

    private static readonly IBrush AxisBrushDark = new SolidColorBrush(Color.Parse("#7D8AA0"));

    private static readonly IBrush AxisBrushLight = new SolidColorBrush(Color.Parse("#52525B"));

    // 浅色主题下坐标轴 / 图例底色跟随主题，避免深灰字压在深色图例底板上（对比度 1.1:1）。
    private static IBrush AxisBrush => Palette.IsDark ? AxisBrushDark : AxisBrushLight;

    private static readonly IBrush LegendTextBrush = Palette.Secondary;

    private static readonly IBrush LegendPanelBrushDark = new SolidColorBrush(Color.Parse("#0F1622"), 0.85);

    private static readonly IBrush LegendPanelBrushLight = new SolidColorBrush(Color.Parse("#FFFFFF"), 0.92);

    private static IBrush LegendPanelBrush => Palette.IsDark ? LegendPanelBrushDark : LegendPanelBrushLight;

    private static readonly IBrush LegendMutedBrush = Palette.Muted;

    private static readonly IBrush TooltipBackground = new SolidColorBrush(Color.Parse("#131924"), 0.97);

    private static readonly IBrush TooltipBorder = new SolidColorBrush(Color.Parse("#2C3646"));

    private static readonly IBrush TooltipTitleBrush = new SolidColorBrush(Color.Parse("#93A0B5"));

    private Rect _plot;

    /// <summary>绘制步长：点数远多于像素时抽样，避免每次重绘遍历全部点。</summary>
    private int _stride = 1;

    // ===== 缩放 / 平移 =====
    private int _zoomBars;            // 0 表示显示全部

    private int _panBars;             // 距最右侧的偏移（根）

    private int _viewStart;           // 当前可见区间起点（含）

    private int _viewEnd;             // 当前可见区间终点（不含）

    private bool _dragging;

    /// <summary>触摸多点：用于双指捏合缩放。</summary>
    private readonly Dictionary<int, Point> _touches = new();

    private double _pinchStartDistance;

    private int _pinchStartZoom;

    private double _dragStartX;

    private int _dragStartPan;

    private int ViewCount => Math.Max(1, _viewEnd - _viewStart);

    private int _count;

    private double _min = 0d;

    private double _max = 1d;

    private int? _hoverIndex;

    private Point _hoverPoint;

    static ChartView()
    {
        AffectsRender<ChartView>(ModelProperty, BackgroundProperty);
    }

    public ChartView()
    {
        ClipToBounds = true;
        // Avalonia 12 移除了 GestureRecognizers / PinchGestureRecognizer；
        // 双指捏合统一走下面的触摸点跟踪（OnPointerPressed / OnPointerMoved）。
        DoubleTapped += OnDoubleTapped;
    }

    /// <summary>图表模型。</summary>
    public ChartModel? Model
    {
        get => GetValue(ModelProperty);
        set => SetValue(ModelProperty, value);
    }

    /// <summary>背景画刷。</summary>
    public IBrush? Background
    {
        get => GetValue(BackgroundProperty);
        set => SetValue(BackgroundProperty, value);
    }

    /// <summary>绘制图表。</summary>
    public override void Render(DrawingContext context)
    {
        var bounds = Bounds;
        if (bounds.Width <= 1 || bounds.Height <= 1)
        {
            return;
        }

        if (Background is { } background)
        {
            context.FillRectangle(background, new Rect(bounds.Size));
        }

        var model = Model;
        if (model is null || model.Points.Count == 0)
        {
            DrawEmpty(context, bounds, model?.EmptyText ?? "暂无数据");
            return;
        }

        _count = model.Points.Count;
        _plot = new Rect(
            LeftPad,
            TopPad,
            Math.Max(2d, bounds.Width - LeftPad - RightPad),
            Math.Max(2d, bounds.Height - TopPad - BottomPad));

        // 可见区间：缩放 / 平移后只渲染这一段
        var visible = _zoomBars <= 0 ? _count : Math.Clamp(_zoomBars, Math.Min(12, _count), _count);
        _viewEnd = Math.Max(visible, _count - Math.Clamp(_panBars, 0, Math.Max(0, _count - visible)));
        _viewStart = Math.Max(0, _viewEnd - visible);

        // 每 3 像素最多画一个点
        _stride = Math.Max(1, ViewCount / Math.Max(1, (int)(_plot.Width / 3d)));

        var (rawMin, rawMax) = ComputeRange(model, _viewStart, _viewEnd);
        var (step, lo, hi) = NiceRange(rawMin, rawMax, 5);
        _min = lo;
        _max = hi;

        DrawBands(context, model);
        DrawGrid(context, step);
        DrawRules(context, model);
        DrawCandles(context, model);
        DrawSeries(context, model);
        DrawMarkers(context, model);
        DrawXLabels(context, model);
        DrawLegend(context, model);
        DrawHover(context, model);
    }

    /// <inheritdoc />
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        var position = e.GetPosition(this);

        // 双指捏合：两指距离变大 → 放大（可见根数变少）
        if (e.Pointer.Type == PointerType.Touch && _touches.ContainsKey(e.Pointer.Id))
        {
            _touches[e.Pointer.Id] = position;
            if (_touches.Count >= 2)
            {
                var two = _touches.Values.ToList();
                var distance = Math.Max(1e-6, Distance(two[0], two[1]));
                var factor = _pinchStartDistance / distance;
                var floor = Math.Min(12, _count);
                var next = (int)Math.Round(_pinchStartZoom * factor);
                next = Math.Clamp(next, floor, Math.Max(floor, _count));
                _zoomBars = next >= _count ? 0 : next;
                _hoverIndex = null;
                RaiseViewChanged();
                InvalidateVisual();
                return;
            }
        }
            // 拖动平移：按像素差换算成根数
            if (_dragging && _count > 0 && _plot.Width > 1)
            {
                var slot = _plot.Width / ViewCount;
                var maxPan = Math.Max(0, _count - ViewCount);
                var moved = (int)Math.Round((_dragStartX - position.X) / Math.Max(1e-6, slot));
                _panBars = Math.Clamp(_dragStartPan + moved, 0, maxPan);
                _hoverIndex = null;
                InvalidateVisual();
                return;
            }

        var index = HitTestIndex(position);
        _hoverPoint = position;

        if (index != _hoverIndex)
        {
            _hoverIndex = index;
        }

        if (index is not null)
        {
            InvalidateVisual();
        }
    }

    /// <inheritdoc />
    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        if (_hoverIndex is not null)
        {
            _hoverIndex = null;
            InvalidateVisual();
        }
    }

    // ==================== 缩放 / 平移交互 ====================

    /// <summary>可见区间变化（缩放 / 平移 / 复位后触发），参数为 (起点, 终点)。</summary>
    public event EventHandler<(int Start, int End)>? ViewChanged;

    private void RaiseViewChanged()
    {
        var range = GetVisibleRange(_count, _zoomBars, _panBars);
        ViewChanged?.Invoke(this, range);
    }

    /// <summary>按「可见根数 + 右侧隐藏根数」算出可见区间，纯计算便于单测。</summary>
    public static (int Start, int End) GetVisibleRange(int count, int zoomBars, int panBars)
    {
        if (count <= 0)
        {
            return (0, 0);
        }

        var visible = zoomBars <= 0 ? count : Math.Clamp(zoomBars, 1, count);
        var end = Math.Max(1, count - Math.Clamp(panBars, 0, Math.Max(0, count - 1)));
        var start = Math.Max(0, end - visible);
        return (start, end);
    }

    /// <summary>整段视图往前/往后挪一根（delta = -1 前一日，+1 后一日）。</summary>
    public void StepRecent(int delta)
    {
        if (_count <= 0)
        {
            return;
        }

        var visible = _zoomBars <= 0 ? _count : Math.Min(_zoomBars, _count);
        var maxPan = Math.Max(0, _count - visible);
        var next = Math.Clamp(_panBars - delta, 0, maxPan);
        if (next == _panBars)
        {
            return;
        }

        _panBars = next;
        InvalidateVisual();
        RaiseViewChanged();
    }

    /// <summary>按钮放大：可见根数 ×0.8。</summary>
    public void ZoomIn() => ZoomBy(0.8d);

    /// <summary>按钮缩小：可见根数 ×1.25。</summary>
    public void ZoomOut() => ZoomBy(1.25d);

    private void ZoomBy(double factor)
    {
        if (_count <= 0)
        {
            return;
        }

        var current = _zoomBars <= 0 ? _count : _zoomBars;
        var floor = Math.Min(12, _count);
        var next = (int)Math.Round(current * factor);
        next = Math.Clamp(next, floor, _count);
        _zoomBars = next >= _count ? 0 : next;

        var visible = _zoomBars <= 0 ? _count : _zoomBars;
        var start = Math.Clamp(_viewStart, 0, Math.Max(0, _count - visible));
        _panBars = Math.Max(0, _count - (start + visible));

        InvalidateVisual();
        RaiseViewChanged();
    }

    /// <summary>复位到「显示全部」。</summary>
    public void ResetView()
    {
        _zoomBars = 0;
        _panBars = 0;
        InvalidateVisual();
    }

    /// <summary>当前可见的 K 线根数（0 表示全部）。</summary>
    public int VisibleBars => _zoomBars <= 0 ? _count : Math.Min(_zoomBars, _count);

    /// <inheritdoc />
    /// <summary>数据或尺寸变化后主动同步一次可见区间（供量与图例联动）。</summary>
    public void NotifyViewSettled()
    {
        InvalidateVisual();
        RaiseViewChanged();
    }

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);

        if (_count <= 0)
        {
            return;
        }

        var position = e.GetPosition(this);
        var anchor = HitTestIndex(position) ?? (_viewEnd - 1);
        var ratio = ViewCount <= 1 ? 0.5d : (anchor - _viewStart) / (double)(ViewCount - 1);

        var current = _zoomBars <= 0 ? _count : _zoomBars;
        var factor = e.Delta.Y > 0 ? 0.82d : 1.22d;
        var next = (int)Math.Round(current * factor);
        var floor = Math.Min(12, _count);
        next = Math.Clamp(next, floor, _count);

        _zoomBars = next >= _count ? 0 : next;

        // 让鼠标位置下的那根 K 线保持在原处
        var visible = _zoomBars <= 0 ? _count : _zoomBars;
        var start = (int)Math.Round(anchor - ratio * (visible - 1));
        start = Math.Clamp(start, 0, Math.Max(0, _count - visible));
        _panBars = Math.Max(0, _count - (start + visible));

        InvalidateVisual();
        e.Handled = true;
    }

    /// <inheritdoc />
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        _hoverPoint = e.GetPosition(this);
        // 触摸：记录触点；双指时进入捏合缩放（触摸不保证 IsLeftButtonPressed）
        if (e.Pointer.Type == PointerType.Touch)
        {
            _touches[e.Pointer.Id] = _hoverPoint;
            if (_touches.Count == 2)
            {
                var two = _touches.Values.ToList();
                _pinchStartDistance = Math.Max(1e-6, Distance(two[0], two[1]));
                _pinchStartZoom = _zoomBars <= 0 ? _count : _zoomBars;
            }
        }

        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed
            && e.Pointer.Type != PointerType.Touch)
        {
            return;
        }

        _dragging = true;
        _dragStartX = _hoverPoint.X;
        _dragStartPan = _panBars;
        e.Pointer.Capture(this);
    }

    /// <inheritdoc />
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        _dragging = false;

        if (_touches.Remove(e.Pointer.Id) && _touches.Count == 0)
        {
            _pinchStartDistance = 0;
        }
        e.Pointer.Capture(null);
    }

    private static double Distance(Point a, Point b)
    {
        var dx = a.X - b.X;
        var dy = a.Y - b.Y;
        return Math.Sqrt(dx * dx + dy * dy);
    }

    /// <summary>双击复位。</summary>
    private void OnDoubleTapped(object? sender, TappedEventArgs e)
    {
        ResetView();
        e.Handled = true;
    }

    /// <summary>顶部图例：颜色 + 名称 + 当前（或悬停）数值，比原来只写 MA5/MA10 清楚。</summary>
    private void DrawLegend(DrawingContext context, ChartModel model)
    {
        if (model.Series.Count == 0)
        {
            return;
        }

        var index = _hoverIndex ?? (_viewEnd - 1);
        var entries = new List<(string Name, string Value, Color Color)>();

        foreach (var series in model.Series)
        {
            var value = index >= 0 && index < series.Values.Length && series.Values[index] is { } raw
                ? FormatValue(raw)
                : "—";
            entries.Add((series.Name, value, series.Color));
        }

        var texts = new List<(FormattedText Text, Color Color)>();
        foreach (var entry in entries)
        {
            texts.Add((Text($"{entry.Name} {entry.Value}", 11.5d, LegendTextBrush), entry.Color));
        }

        var width = texts.Max(t => t.Text.Width) + 20d;
        var height = texts.Count * 16.5d + 8d;
        var origin = new Point(_plot.X + 6d, _plot.Y + 4d);

        context.FillRectangle(LegendPanelBrush, new Rect(origin.X, origin.Y, width, height));

        var y = origin.Y + 4d;
        foreach (var (text, color) in texts)
        {
            context.FillRectangle(new SolidColorBrush(color), new Rect(origin.X + 6d, y + 3.5d, 8d, 3d));
            context.DrawText(text, new Point(origin.X + 18d, y));
            y += 16.5d;
        }

        if (_zoomBars > 0)
        {
            var touch = OperatingSystem.IsAndroid() || OperatingSystem.IsIOS();
        var hint = Text(touch
            ? $"显示 {VisibleBars} 根 · 双指缩放 · 单指平移"
            : $"显示 {VisibleBars} 根 · 滚轮缩放 · 拖动平移 · 双击复位", 10d, LegendMutedBrush);
            context.DrawText(hint, new Point(_plot.Right - hint.Width - 2d, _plot.Y + 4d));
        }
    }
    private int? HitTestIndex(Point position)
    {
        if (_count <= 0 || _plot.Width <= 1)
        {
            return null;
        }

        if (position.X < _plot.X || position.X > _plot.Right || position.Y < _plot.Y - 6 || position.Y > _plot.Bottom + 6)
        {
            return null;
        }

        var ratio = (position.X - _plot.X) / _plot.Width;
        var index = _viewStart + (int)Math.Floor(ratio * ViewCount);
        return Math.Clamp(index, _viewStart, Math.Max(_viewStart, _viewEnd - 1));
    }

    private double X(int index) => _count <= 0 ? _plot.X : _plot.X + (index - _viewStart + 0.5d) * _plot.Width / ViewCount;

    private double Y(double value)
    {
        var span = _max - _min;
        if (span <= 1e-12)
        {
            return _plot.Center.Y;
        }

        return _plot.Bottom - (value - _min) / span * _plot.Height;
    }

    private static (double Min, double Max) ComputeRange(ChartModel model, int start, int end)
    {
        var min = double.MaxValue;
        var max = double.MinValue;

        foreach (var series in model.Series)
        {
            for (var i = Math.Max(0, start); i < Math.Min(end, series.Values.Length); i++)
            {
                if (series.Values[i] is not { } value || double.IsNaN(value) || double.IsInfinity(value))
                {
                    continue;
                }

                min = Math.Min(min, value);
                max = Math.Max(max, value);
            }
        }

        if (model.Candles is { } candles)
        {
            for (var i = Math.Max(0, start); i < Math.Min(end, candles.Low.Length); i++)
            {
                min = Math.Min(min, candles.Low[i]);
                max = Math.Max(max, candles.High[i]);
            }
        }

        foreach (var band in model.Bands)
        {
            min = Math.Min(min, Math.Min(band.From, band.To));
            max = Math.Max(max, Math.Max(band.From, band.To));
        }

        foreach (var rule in model.Rules)
        {
            min = Math.Min(min, rule.Value);
            max = Math.Max(max, rule.Value);
        }

        if (min > max)
        {
            return (0d, 1d);
        }

        var padding = (max - min) * 0.08d;
        if (padding < 1e-6)
        {
            padding = Math.Max(Math.Abs(max) * 0.05d, 0.5d);
        }

        return (min - padding, max + padding);
    }

    private static (double Step, double Min, double Max) NiceRange(double min, double max, int targetTicks)
    {
        if (double.IsNaN(min) || double.IsNaN(max) || double.IsInfinity(min) || double.IsInfinity(max))
        {
            return (1d, 0d, 1d);
        }

        if (max - min <= 1e-9)
        {
            var pad = Math.Max(Math.Abs(max) * 0.1d, 1e-3);
            min -= pad;
            max += pad;
        }

        var rawStep = (max - min) / Math.Max(1, targetTicks);
        var magnitude = Math.Pow(10d, Math.Floor(Math.Log10(rawStep)));
        var normalized = rawStep / magnitude;
        var nice = normalized <= 1d ? 1d
            : normalized <= 2d ? 2d
            : normalized <= 2.5d ? 2.5d
            : normalized <= 5d ? 5d
            : 10d;
        var step = nice * magnitude;

        var lo = Math.Floor(min / step) * step;
        var hi = Math.Ceiling(max / step) * step;
        if (hi - lo < step)
        {
            hi = lo + step;
        }

        return (step, lo, hi);
    }

    private void DrawGrid(DrawingContext context, double step)
    {
        var gridPen = new Pen(new SolidColorBrush(Color.Parse("#232B38"), 0.85), 1d);
        var zeroPen = new Pen(new SolidColorBrush(Color.Parse("#3A4356"), 0.9), 1d, new DashStyle(new[] { 5d, 4d }, 0d));

        for (var value = _min; value <= _max + step * 0.5d; value += step)
        {
            var y = Y(value);
            context.DrawLine(Math.Abs(value) < step * 0.001d ? zeroPen : gridPen, new Point(_plot.X, y), new Point(_plot.Right, y));

            var text = FormatAxis(value);
            var label = Text(text, 10d, AxisBrush);
            context.DrawText(label, new Point(_plot.X - 9d - label.Width, y - label.Height / 2d));
        }
    }

    private void DrawBands(DrawingContext context, ChartModel model)
    {
        foreach (var band in model.Bands)
        {
            var y1 = Y(Math.Max(band.From, _min));
            var y2 = Y(Math.Min(band.To, _max));
            var top = Math.Min(y1, y2);
            var height = Math.Abs(y1 - y2);

            if (height <= 0.5d)
            {
                continue;
            }

            context.FillRectangle(new SolidColorBrush(band.Color, 0.15d), new Rect(_plot.X, top, _plot.Width, height));
        }
    }

    private void DrawRules(DrawingContext context, ChartModel model)
    {
        foreach (var rule in model.Rules)
        {
            if (rule.Value < _min || rule.Value > _max)
            {
                continue;
            }

            var y = Y(rule.Value);
            var pen = new Pen(new SolidColorBrush(rule.Color, 0.65d), 1d,
                rule.Dashed ? new DashStyle(new[] { 4d, 4d }, 0d) : null);
            context.DrawLine(pen, new Point(_plot.X, y), new Point(_plot.Right, y));

            if (string.IsNullOrEmpty(rule.Label))
            {
                continue;
            }

            var label = Text(rule.Label!, 10d, new SolidColorBrush(rule.Color, 0.95d));
            var rect = new Rect(_plot.Right - label.Width - 10d, y - label.Height - 2d, label.Width + 8d, label.Height + 2d);
            context.FillRectangle(new SolidColorBrush(Color.Parse("#0E121A"), 0.9d), rect);
            context.DrawText(label, new Point(rect.X + 4d, rect.Y));
        }
    }

    private void DrawSeries(DrawingContext context, ChartModel model)
    {
        foreach (var series in model.Series)
        {
            if (series.Values.Length == 0)
            {
                continue;
            }

            var pen = new Pen(
                new SolidColorBrush(series.Color),
                series.Thickness,
                series.Dashed ? new DashStyle(new[] { 4d, 3d }, 0d) : null);

            var path = new StreamGeometry();
            var hasPoint = false;

            using (var geometry = path.Open())
            {
                var open = false;
                var lastIndex = -1;

                for (var i = Math.Max(_viewStart, 0); i < Math.Min(_viewEnd, series.Values.Length); i += _stride)
                {
                    var value = series.Values[i];
                    if (value is null || double.IsNaN(value.Value))
                    {
                        if (open)
                        {
                            geometry.EndFigure(false);
                            open = false;
                        }

                        continue;
                    }

                    var point = new Point(X(i), Y(value.Value));
                    if (!open)
                    {
                        geometry.BeginFigure(point, false);
                        open = true;
                    }
                    else
                    {
                        geometry.LineTo(point);
                    }

                    lastIndex = i;
                    hasPoint = true;
                }

                if (open)
                {
                    geometry.EndFigure(false);
                }

                _ = lastIndex;
            }

            if (!hasPoint)
            {
                continue;
            }

            if (series.Fill)
            {
                DrawSeriesFill(context, series);
            }

            context.DrawGeometry(null, pen, path);
        }
    }

    /// <summary>为第一条连续曲线补充渐变面积，增强视觉层次。</summary>
    private void DrawSeriesFill(DrawingContext context, ChartSeries series)
    {
        var firstIndex = -1;
        var lastIndex = -1;

        for (var i = 0; i < series.Values.Length && i < _count; i++)
        {
            if (series.Values[i] is null)
            {
                if (firstIndex >= 0)
                {
                    break;
                }

                continue;
            }

            if (firstIndex < 0)
            {
                firstIndex = i;
            }

            lastIndex = i;
        }

        if (firstIndex < 0 || lastIndex <= firstIndex)
        {
            return;
        }

        var geometry = new StreamGeometry();
        using (var path = geometry.Open())
        {
            path.BeginFigure(new Point(X(firstIndex), _plot.Bottom), true);
            for (var i = firstIndex; i <= lastIndex; i++)
            {
                if (series.Values[i] is { } value)
                {
                    path.LineTo(new Point(X(i), Y(value)));
                }
            }

            path.LineTo(new Point(X(lastIndex), _plot.Bottom));
            path.EndFigure(true);
        }

        var brush = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(0, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(series.Color, 0d),
                new GradientStop(Color.FromArgb(0, series.Color.R, series.Color.G, series.Color.B), 1d),
            },
        };

        using (context.PushOpacity(0.22d))
        {
            context.DrawGeometry(brush, null, geometry);
        }
    }

    private void DrawCandles(DrawingContext context, ChartModel model)
    {
        var candles = model.Candles;
        if (candles is null || candles.Close.Length == 0)
        {
            return;
        }

        var bodyWidth = Math.Max(1.2d, Math.Min(11d, _plot.Width / ViewCount * 0.62d));
        var upBrush = new SolidColorBrush(Color.Parse("#FF5C6C"));
        var downBrush = new SolidColorBrush(Color.Parse("#2BD9A0"));
        var upPen = new Pen(upBrush, 1d);
        var downPen = new Pen(downBrush, 1d);

        for (var i = _viewStart; i < _viewEnd && i < candles.Close.Length; i += _stride)
        {
            var open = candles.Open[i];
            var close = candles.Close[i];
            var high = candles.High[i];
            var low = candles.Low[i];
            var isUp = close >= open;
            var brush = isUp ? upBrush : downBrush;
            var pen = isUp ? upPen : downPen;

            var x = X(i);
            context.DrawLine(pen, new Point(x, Y(high)), new Point(x, Y(low)));

            var top = Y(Math.Max(open, close));
            var bottom = Y(Math.Min(open, close));
            var height = Math.Max(1d, bottom - top);
            context.FillRectangle(brush, new Rect(x - bodyWidth / 2d, top, bodyWidth, height));
        }
    }

    private void DrawMarkers(DrawingContext context, ChartModel model)
    {
        foreach (var marker in model.Markers)
        {
            if (marker.Index < _viewStart || marker.Index >= _viewEnd)
            {
                continue;
            }

            var x = X(marker.Index);
            var y = Y(marker.Value);
            var brush = new SolidColorBrush(marker.Color);

            // 买入点画在价格下方（红色向上三角），卖出点画在上方（绿色向下三角）
            var center = marker.IsBuy ? new Point(x, y + 11d) : new Point(x, y - 11d);
            DrawTriangle(context, center, 4.6d, marker.IsBuy, brush);
        }
    }

    private static void DrawTriangle(DrawingContext context, Point center, double size, bool pointingUp, IBrush brush)
    {
        var geometry = new StreamGeometry();
        using (var path = geometry.Open())
        {
            if (pointingUp)
            {
                path.BeginFigure(new Point(center.X, center.Y - size), true);
                path.LineTo(new Point(center.X - size, center.Y + size));
                path.LineTo(new Point(center.X + size, center.Y + size));
            }
            else
            {
                path.BeginFigure(new Point(center.X, center.Y + size), true);
                path.LineTo(new Point(center.X - size, center.Y - size));
                path.LineTo(new Point(center.X + size, center.Y - size));
            }

            path.EndFigure(true);
        }

        context.DrawGeometry(brush, null, geometry);
    }

    private void DrawXLabels(DrawingContext context, ChartModel model)
    {
        var labelCount = Math.Clamp((int)(_plot.Width / 120d), 2, 8);
        var lastLabel = string.Empty;

        for (var i = 0; i <= labelCount; i++)
        {
            var index = _viewStart + (int)Math.Round(i * Math.Max(0, ViewCount - 1) / (double)labelCount);
            index = Math.Clamp(index, _viewStart, Math.Max(_viewStart, _viewEnd - 1));

            var text = model.Points[index].Label;

            // 同一标签只画一次，避免相邻刻度重复（例如同一个月出现两次）
            if (string.IsNullOrEmpty(text) || text == lastLabel)
            {
                continue;
            }

            lastLabel = text;
            var label = Text(text, 10d, AxisBrush);
            var x = Math.Clamp(X(index) - label.Width / 2d, _plot.X, _plot.Right - label.Width);
            context.DrawText(label, new Point(x, _plot.Bottom + 7d));
        }
    }

    private void DrawHover(DrawingContext context, ChartModel model)
    {
        if (_hoverIndex is not { } index || index < _viewStart || index >= _viewEnd)
        {
            return;
        }

        var x = X(index);
        var crosshair = new Pen(new SolidColorBrush(Color.Parse("#8FA0B8"), 0.55d), 1d, new DashStyle(new[] { 3d, 3d }, 0d));
        context.DrawLine(crosshair, new Point(x, _plot.Y), new Point(x, _plot.Bottom));

        var rows = new List<(string Name, string Value, Color Color)>();

        foreach (var series in model.Series)
        {
            if (index < series.Values.Length && series.Values[index] is { } value)
            {
                var point = new Point(x, Y(value));
                context.DrawEllipse(new SolidColorBrush(series.Color), null, point, 3.2d, 3.2d);
                rows.Add((series.Name, FormatValue(value), series.Color));
            }
        }

        if (model.Candles is { } candles && index < candles.Close.Length)
        {
            var point = new Point(x, Y(candles.Close[index]));
            context.DrawEllipse(new SolidColorBrush(Color.Parse("#E9EEF7")), null, point, 2.6d, 2.6d);
        }

        if (rows.Count == 0)
        {
            return;
        }

        var dateText = model.Points[index].Date.ToString("yyyy-MM-dd");
        var title = Text(dateText, 10.5d, TooltipTitleBrush);

        var maxWidth = title.Width;
        var valueTexts = new List<FormattedText>();

        foreach (var row in rows)
        {
            var name = Text(row.Name + "  ", 11d, new SolidColorBrush(Color.Parse("#93A0B5")));
            var value = Text(row.Value, 11.5d, new SolidColorBrush(row.Color));
            valueTexts.Add(name);
            valueTexts.Add(value);
            maxWidth = Math.Max(maxWidth, name.Width + value.Width);
        }

        const double padding = 10d;
        var width = maxWidth + padding * 2d;
        var height = title.Height + 8d + rows.Count * 17d + padding;

        var left = x + 14d;
        if (left + width > Bounds.Width - 4d)
        {
            left = x - width - 14d;
        }

        var top = Math.Clamp(_hoverPoint.Y - height / 2d, 4d, Bounds.Height - height - 4d);
        var rect = new Rect(left, top, width, height);

        context.DrawRectangle(TooltipBackground, new Pen(TooltipBorder, 1d), rect);
        context.DrawText(title, new Point(rect.X + padding, rect.Y + 8d));

        var cursorY = rect.Y + 8d + title.Height + 5d;
        var index2 = 0;
        foreach (var row in rows)
        {
            var name = valueTexts[index2];
            var value = valueTexts[index2 + 1];
            context.DrawText(name, new Point(rect.X + padding, cursorY));
            context.DrawText(value, new Point(rect.Right - padding - value.Width, cursorY));
            cursorY += 17d;
            index2 += 2;
        }
    }

    private void DrawEmpty(DrawingContext context, Rect bounds, string message)
    {
        var text = Text(message, 12.5d, new SolidColorBrush(Color.Parse("#5C6880")));
        context.DrawText(text, new Point(bounds.Center.X - text.Width / 2d, bounds.Center.Y - text.Height / 2d));
    }

    private string FormatAxis(double value)
    {
        var model = Model;
        if (model is null)
        {
            return value.ToString("0.##", CultureInfo.InvariantCulture);
        }

        if (model.IsPercent)
        {
            return value.ToString("0.#", CultureInfo.InvariantCulture) + "%";
        }

        var format = model.ValueFormat;
        if (format == "#,##0")
        {
            return value.ToString("#,##0", CultureInfo.InvariantCulture);
        }

        return value.ToString(format.Length > 0 ? format : "0.##", CultureInfo.InvariantCulture);
    }

    private string FormatValue(double value)
    {
        var model = Model;
        if (model is null)
        {
            return value.ToString("0.00", CultureInfo.InvariantCulture);
        }

        if (model.IsPercent)
        {
            return value.ToString("+0.00;-0.00;0.00", CultureInfo.InvariantCulture) + "%";
        }

        var text = model.ValueFormat == "#,##0"
            ? value.ToString("#,##0", CultureInfo.InvariantCulture)
            : value.ToString(model.ValueFormat.Length > 0 ? model.ValueFormat : "0.00", CultureInfo.InvariantCulture);

        return string.IsNullOrEmpty(model.Unit) ? text : text + model.Unit;
    }

    private static FormattedText Text(string text, double size, IBrush brush) =>
        new(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, LabelTypeface, size, brush);
}
