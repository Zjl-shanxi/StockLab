using System;
using System.Threading;

namespace StockLab.UI.Common;

/// <summary>
/// 帧率计量：由平台层每帧回调一次，这里算最近一秒的真实帧率。
/// <para>
/// Android 上 Avalonia 走 SurfaceView，<c>dumpsys gfxinfo</c> 统计不到，
/// 只能自己在 Choreographer 回调里数帧，才能判断「卡」到底是应用没画完还是设备本身跑不高。
/// </para>
/// </summary>
public static class FrameMeter
{
    private static long _lastFrameTicks;
    private static long _framesInWindow;
    private static long _windowStartTicks;
    private static double _fps;
    private static double _worstFrameMs;
    private static bool _enabled = true;

    /// <summary>是否采集（关闭时零开销）。</summary>
    public static bool Enabled
    {
        get => Volatile.Read(ref _enabled);
        set => Volatile.Write(ref _enabled, value);
    }

    /// <summary>最近一秒的帧率。</summary>
    public static double Fps => Volatile.Read(ref _fps);

    /// <summary>最近一秒里最慢的一帧耗时（毫秒），用来发现卡顿尖峰。</summary>
    public static double WorstFrameMs => Volatile.Read(ref _worstFrameMs);

    /// <summary>平台层每帧调用一次。</summary>
    public static void ReportFrame(long timestampNanos)
    {
        if (!Enabled || timestampNanos <= 0)
        {
            return;
        }

        var previous = Interlocked.Exchange(ref _lastFrameTicks, timestampNanos);
        if (previous > 0 && timestampNanos > previous)
        {
            var ms = (timestampNanos - previous) / 1_000_000d;
            if (ms > Volatile.Read(ref _worstFrameMs))
            {
                Volatile.Write(ref _worstFrameMs, ms);
            }
        }

        Interlocked.Increment(ref _framesInWindow);

        var start = Interlocked.Read(ref _windowStartTicks);
        if (start == 0)
        {
            Interlocked.Exchange(ref _windowStartTicks, timestampNanos);
            return;
        }

        var elapsed = timestampNanos - start;
        if (elapsed < 1_000_000_000L)
        {
            return;
        }

        var frames = Interlocked.Exchange(ref _framesInWindow, 0);
        Interlocked.Exchange(ref _windowStartTicks, timestampNanos);
        Volatile.Write(ref _fps, frames * 1_000_000_000d / elapsed);
        Volatile.Write(ref _worstFrameMs, 0);
    }

    /// <summary>供界面显示的文本。</summary>
    public static string Describe()
    {
        var fps = Fps;
        var worst = WorstFrameMs;
        return fps <= 0 ? "FPS --" : $"FPS {fps:0} · 最慢 {worst:0}ms";
    }
}
