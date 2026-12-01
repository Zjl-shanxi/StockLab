// ********************************************
//  ClassName：       AppLog.cs
//  CreateTime：      2026-11-30  17:32
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-11-30  17:33
//  UpdateAuthor：    DeepSeek
// ********************************************

using System.Diagnostics;

namespace StockLab.UI.Common;

/// <summary>
/// 轻量日志门面：桌面端由宿主初始化为 Serilog 文件日志，
/// 浏览器/移动端未初始化时自动退化为 Debug 输出，避免平台差异影响业务代码。
/// </summary>
public static class AppLog
{
    private static Action<string>? _info;

    private static Action<string, Exception?>? _error;

    /// <summary>是否已接入宿主日志。</summary>
    public static bool IsInitialized => _info is not null;

    /// <summary>注入日志实现。</summary>
    public static void Initialize(Action<string> info, Action<string, Exception?> error)
    {
        _info = info;
        _error = error;
    }

    /// <summary>记录信息日志。</summary>
    public static void Info(string message)
    {
        if (_info is not null)
        {
            _info(message);
            return;
        }

        Debug.WriteLine("[INFO] " + message);
    }

    /// <summary>记录异常日志。</summary>
    public static void Error(string message, Exception? exception = null)
    {
        if (_error is not null)
        {
            _error(message, exception);
            return;
        }

        Debug.WriteLine("[ERROR] " + message + (exception is null ? string.Empty : " :: " + exception));
    }
}
