// ********************************************
//  ClassName：       WindowChrome.cs
//  CreateTime：      2026-12-01  10:22
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-01  10:24
//  UpdateAuthor：    DeepSeek
// ********************************************

using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace StockLab.UI.Common;

/// <summary>
/// 窗口外观：让 Windows 原生标题栏跟随白天 / 黑夜主题，
/// 解决「深色界面顶着一条白色标题栏」的割裂感（Windows 10 1809+ / Windows 11）。
/// </summary>
public static class WindowChrome
{
    private const int DwmwaUseImmersiveDarkMode = 20;

    private const int DwmwaUseImmersiveDarkModeLegacy = 19;

    /// <summary>应用标题栏主题。</summary>
    public static void ApplyTheme(Window window, bool dark)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        try
        {
            var handle = window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (handle == IntPtr.Zero)
            {
                return;
            }

            var value = dark ? 1 : 0;
            if (DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref value, sizeof(int)) != 0)
            {
                // Windows 10 早期版本用 19
                DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkModeLegacy, ref value, sizeof(int));
            }
        }
        catch (Exception ex)
        {
            AppLog.Error("设置标题栏主题失败", ex);
        }
    }

    [DllImport("dwmapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
