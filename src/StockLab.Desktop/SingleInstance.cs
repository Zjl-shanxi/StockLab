// ********************************************
//  ClassName：       SingleInstance.cs
//  CreateTime：      2026-12-03  10:50
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-03  10:54
//  UpdateAuthor：    DeepSeek
//  ********************************************

using System.Diagnostics;

namespace StockLab.Desktop;

/// <summary>
/// 单实例运行：第二个进程只负责把前一个实例唤醒（主窗口拉回前台），然后自己退出。
/// 用命名 Mutex 判重 + 命名事件做唤醒信号，不依赖窗口标题。
/// </summary>
internal static class SingleInstance
{
    private const string MutexName = @"Global\JaSeq.StockLab.Instance";

    private const string WakeEventName = @"Global\JaSeq.StockLab.Wake";

    private static Mutex? _mutex;

    private static EventWaitHandle? _wakeEvent;

    /// <summary>
    /// 尝试成为唯一实例。
    /// </summary>
    /// <param name="onWake">收到唤醒信号时执行的动作（在后台线程触发，调用方需切回 UI 线程）。</param>
    /// <returns>true 表示当前进程是第一个实例；false 表示已有实例在运行（已发送唤醒信号）。</returns>
    public static bool TryAcquire(Action onWake)
    {
        try
        {
            _mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
            if (!createdNew)
            {
                // 已有实例在跑：发唤醒信号后退出
                try
                {
                    if (EventWaitHandle.TryOpenExisting(WakeEventName, out var existing))
                    {
                        using (existing)
                        {
                            existing.Set();
                        }
                    }
                }
                catch
                {
                    // 唤醒失败不影响"不重复启动"这个目标
                }

                return false;
            }

            _wakeEvent = new EventWaitHandle(false, EventResetMode.AutoReset, WakeEventName);

            var thread = new Thread(() =>
            {
                while (true)
                {
                    try
                    {
                        _wakeEvent.WaitOne();
                        onWake();
                    }
                    catch (ObjectDisposedException)
                    {
                        return;
                    }
                    catch (Exception ex)
                    {
                        Trace.WriteLine("唤醒处理失败: " + ex.Message);
                    }
                }
            })
            {
                IsBackground = true,
                Name = "JaSeq-Wake",
            };

            thread.Start();
            return true;
        }
        catch (Exception)
        {
            // 拿不到 Mutex（权限等）时退化为允许多开，不要挡住启动
            return true;
        }
    }

    /// <summary>释放实例锁。</summary>
    public static void Release()
    {
        try
        {
            _wakeEvent?.Dispose();
            _wakeEvent = null;
            _mutex?.ReleaseMutex();
            _mutex?.Dispose();
            _mutex = null;
        }
        catch
        {
            // 退出路径，忽略
        }
    }
}
