// ********************************************
//  ClassName：       GlobalHotkey.cs
//  CreateTime：      2026-12-02  11:48
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-02  11:52
//  UpdateAuthor：    DeepSeek
//  ********************************************

using System.Runtime.InteropServices;
using Avalonia.Threading;
using StockLab.Core.Models;

namespace StockLab.UI.Common;

/// <summary>
/// 全局热键：在独立线程上用 RegisterHotKey 注册（hWnd = NULL 时 WM_HOTKEY 会投递到该线程的消息队列），
/// 自己跑一个 GetMessage 循环，命中后切回 UI 线程执行回调。仅 Windows 生效。
/// </summary>
public static class GlobalHotkey
{
    private const int WmHotkey = 0x0312;

    private const int WmQuit = 0x0012;

    private const int HotkeyId = 0x4A51;

    private static Thread? _thread;

    private static uint _threadId;

    private static uint _modifiers;

    private static uint _virtualKey;

    private static bool _running;

    /// <summary>注册（或替换）全局热键；失败时返回 false 并给出原因。</summary>
    public static bool Start(string? text, out string message)
    {
        message = string.Empty;

        if (!OperatingSystem.IsWindows())
        {
            message = "仅 Windows 支持全局热键";
            PortfolioShortcuts.IsRegistered = false;
            PortfolioShortcuts.Status = message;
            return false;
        }

        if (!HotkeyParser.TryParse(text, out var spec, out var error))
        {
            message = error;
            PortfolioShortcuts.IsRegistered = false;
            PortfolioShortcuts.Status = "热键无效：" + error;
            return false;
        }

        Stop();

        _modifiers = spec.Modifiers;
        _virtualKey = spec.VirtualKey;

        var ready = new ManualResetEventSlim(false);
        var ok = false;
        string? failure = null;

        _thread = new Thread(() =>
        {
            _threadId = GetCurrentThreadId();
            ok = RegisterHotKey(IntPtr.Zero, HotkeyId, _modifiers, _virtualKey);
            if (!ok)
            {
                failure = "注册失败（可能已被其他程序占用）";
                ready.Set();
                return;
            }

            _running = true;
            ready.Set();

            while (GetMessage(out var msg, IntPtr.Zero, 0, 0))
            {
                if (msg.message == WmHotkey && msg.wParam == (IntPtr)HotkeyId)
                {
                    Dispatcher.UIThread.Post(() =>
                    {
                        try
                        {
                            PortfolioShortcuts.InvokeToggleFloating();
                        }
                        catch (Exception ex)
                        {
                            AppLog.Error("全局热键回调失败", ex);
                        }
                    });
                }
            }

            UnregisterHotKey(IntPtr.Zero, HotkeyId);
            _running = false;
        })
        {
            IsBackground = true,
            Name = "JaSeq-Hotkey",
        };

        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        ready.Wait(1500);

        PortfolioShortcuts.IsRegistered = ok;
        PortfolioShortcuts.Status = ok
            ? $"已注册 {spec.Display}"
            : failure ?? "注册失败";
        message = PortfolioShortcuts.Status;
        return ok;
    }

    /// <summary>停止当前热键。</summary>
    public static void Stop()
    {
        if (_thread is null)
        {
            return;
        }

        try
        {
            if (_threadId != 0)
            {
                PostThreadMessage(_threadId, WmQuit, IntPtr.Zero, IntPtr.Zero);
            }

            _thread.Join(600);
        }
        catch (Exception ex)
        {
            AppLog.Error("注销全局热键失败", ex);
        }
        finally
        {
            _thread = null;
            _threadId = 0;
            _running = false;
            PortfolioShortcuts.IsRegistered = false;
        }
    }

    /// <summary>当前是否已注册。</summary>
    public static bool IsRunning => _running;

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UnregisterHotKey(IntPtr hWnd, int id);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool PostThreadMessage(uint idThread, int msg, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr hwnd;
        public int message;
        public IntPtr wParam;
        public IntPtr lParam;
        public int time;
        public int ptX;
        public int ptY;
    }
}
