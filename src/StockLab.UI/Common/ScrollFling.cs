using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace StockLab.UI.Common;

/// <summary>
/// 触摸惯性滑动。
/// <para>
/// Avalonia 在 Android 上没有松手滑行，手指一抬就停，手感像「拖」而不像「滑」。
/// 触摸拖动会被手势识别器接管，ScrollViewer 收不到 PointerReleased，
/// 所以这里改用 ScrollChanged 的位移与时间推算速度：手停 110ms 后按最后一段速度继续滑行并按帧衰减。
/// </para>
/// </summary>
public static class ScrollFling
{
    /// <summary>每帧速度衰减系数（16ms 一帧）。</summary>
    private const double Friction = 0.92d;

    /// <summary>低于这个速度（DIP/ms）就停下。</summary>
    private const double MinVelocity = 0.015d;

    /// <summary>初速度上限（DIP/ms），避免一次甩动滚太远。</summary>
    private const double MaxVelocity = 3.5d;

    /// <summary>只用最近这段时间内的采样算速度。</summary>
    private const double SampleWindowMs = 80d;

    /// <summary>多久没有新的滚动就认为手指已松开。</summary>
    private const double ReleaseIdleMs = 110d;

    private sealed class State
    {
        public State(ScrollViewer scroll) => Scroll = scroll;

        public ScrollViewer Scroll { get; }

        public List<(double Time, double Offset)> Samples { get; } = new(12);

        public DispatcherTimer FlungTimer { get; } = new() { Interval = TimeSpan.FromMilliseconds(16) };

        public DispatcherTimer IdleTimer { get; } = new() { Interval = TimeSpan.FromMilliseconds(ReleaseIdleMs) };

        public double Velocity { get; set; }

        /// <summary>
        /// 自己驱动滚动后的一小段静默期。
        /// ScrollChanged 是布局阶段才发出的，赋值那一刻置的「自己人」标志早已复位，
        /// 只能按时间窗口判断，否则每滚一帧就会把自己刹停。
        /// </summary>
        public double IgnoreUntil { get; set; }

        /// <summary>按下点的锚点：快速滑动只产生一两个 ScrollChanged，用它兜底算平均速度。</summary>
        public double AnchorTime { get; set; }

        public double AnchorOffset { get; set; }
    }

    private static double Now => Environment.TickCount64;

    /// <summary>
    /// 是否启用。默认关闭：模拟器上无法可靠复现触摸滚动（一次手势直接滚到页底），
    /// 惯性参数没有经过真机校准，开着反而可能滚过头。确认手感后再改成 true。
    /// </summary>
    public static bool Enabled { get; set; }

    /// <summary>给指定 ScrollViewer 挂上惯性滑动。</summary>
    public static void Attach(ScrollViewer scroll)
    {
        if (!Enabled)
        {
            return;
        }

        var state = new State(scroll);

        scroll.ScrollChanged += (_, _) => OnScrollChanged(state);

        // 松手事件被手势识别器吞掉，但按下一定收得到，用它记锚点
        scroll.AddHandler(
            InputElement.PointerPressedEvent,
            (_, _) => OnPressed(state),
            RoutingStrategies.Tunnel);

        state.FlungTimer.Tick += (_, _) => Tick(state);
        state.IdleTimer.Tick += (_, _) => OnIdle(state);
    }

    private static void OnPressed(State state)
    {

        Stop(state);
        state.AnchorTime = Now;
        state.AnchorOffset = state.Scroll.Offset.Y;
        state.Samples.Clear();
    }

    private static void OnScrollChanged(State state)
    {
        // 刚由惯性驱动出来的滚动，不算用户操作
        if (Now < state.IgnoreUntil)
        {
            return;
        }

        // 用户又开始拖了：立刻刹车
        Stop(state);

        var time = Now;
        state.Samples.Add((time, state.Scroll.Offset.Y));

        while (state.Samples.Count > 2 && time - state.Samples[0].Time > SampleWindowMs * 2d)
        {
            state.Samples.RemoveAt(0);
        }

        state.IdleTimer.Stop();
        state.IdleTimer.Start();
    }

    /// <summary>手停了：用最后一段位移算速度并继续滑行。</summary>
    private static void OnIdle(State state)
    {
        state.IdleTimer.Stop();

        var samples = state.Samples;
        (double Time, double Offset) last = samples.Count > 0
            ? samples[^1]
            : (Now, state.Scroll.Offset.Y);

        (double Time, double Offset) first;
        if (samples.Count >= 2)
        {
            first = samples[0];
            for (var i = samples.Count - 1; i >= 0; i--)
            {
                if (last.Time - samples[i].Time > SampleWindowMs)
                {
                    first = i + 1 < samples.Count ? samples[i + 1] : samples[i];
                    break;
                }

                first = samples[i];
            }
        }
        else
        {
            first = (state.AnchorTime, state.AnchorOffset);
        }

        samples.Clear();

        var dt = last.Time - first.Time;
        if (dt < 1d)
        {
            return;
        }

        var velocity = (last.Offset - first.Offset) / dt;
        if (Math.Abs(velocity) < MinVelocity)
        {
            return;
        }

        state.Velocity = Math.Clamp(velocity, -MaxVelocity, MaxVelocity);
        if (!state.FlungTimer.IsEnabled)
        {
            state.FlungTimer.Start();
        }
    }

    private static void Tick(State state)
    {
        var scroll = state.Scroll;
        var offset = scroll.Offset;
        var max = Math.Max(0d, scroll.Extent.Height - scroll.Viewport.Height);

        // 还没测出行程就先不滑，避免把内容顶到底
        if (max <= 0d)
        {
            return;
        }

        // 已经到顶 / 到底就停
        if ((state.Velocity < 0 && offset.Y >= max - 0.5d) || (state.Velocity > 0 && offset.Y <= 0.5d))
        {
            Stop(state);
            return;
        }

        state.IgnoreUntil = Now + 60d;
        var next = Math.Clamp(offset.Y + state.Velocity * 16d, 0d, max);
        scroll.Offset = new Vector(offset.X, next);

        state.Velocity *= Friction;

        if (Math.Abs(state.Velocity) < MinVelocity)
        {
            Stop(state);
        }
    }

    private static void Stop(State state)
    {
        state.Velocity = 0d;
        if (state.FlungTimer.IsEnabled)
        {
            state.FlungTimer.Stop();
        }
    }
}
