using System.Diagnostics;

namespace StockLab.UI.Common;

/// <summary>
/// 启动耗时打点：从进程进入 Main 开始计时，在各关键节点打印距启动的毫秒数。
/// 只在启动阶段用，输出到控制台和日志文件，便于对比优化前后的冷启动。
/// </summary>
public static class StartupTrace
{
    private static readonly Stopwatch Watch = Stopwatch.StartNew();

    /// <summary>是否启用（默认启用，输出开销极小）。</summary>
    public static bool Enabled { get; set; } = true;

    /// <summary>从 Main 的第一行调用，重置计时。</summary>
    public static void Start()
    {
        Watch.Restart();
    }

    /// <summary>当前距启动的毫秒数。</summary>
    public static double ElapsedMs => Watch.Elapsed.TotalMilliseconds;

    /// <summary>打一个点。</summary>
    public static void Mark(string name)
    {
        if (!Enabled)
        {
            return;
        }

        var line = $"[启动] {name} @ {Watch.Elapsed.TotalMilliseconds:0}ms";
        Console.WriteLine("[JaSeq] " + line);
        AppLog.Info(line);
    }
}
