// ********************************************
//  ClassName：       PortfolioShortcuts.cs
//  CreateTime：      2026-12-02  11:26
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-02  11:28
//  UpdateAuthor：    DeepSeek
//  ********************************************

namespace StockLab.UI.Common;

/// <summary>
/// 快捷键动作总线：UI 侧登记“做什么”，桌面宿主负责注册全局热键并调用。
/// （全局热键依赖 Win32，放在 Desktop 项目里实现，UI 保持跨平台。）
/// </summary>
public static class PortfolioShortcuts
{
    /// <summary>切换浮窗显示 / 隐藏。</summary>
    public static Action? ToggleFloating { get; set; }

    /// <summary>热键文本变化时触发（桌面宿主据此重新注册）。</summary>
    public static event Action<string>? HotkeyChanged;

    /// <summary>是否真的注册了全局热键（桌面宿主回填）。</summary>
    public static bool IsRegistered { get; set; }

    /// <summary>注册状态说明（失败原因等）。</summary>
    public static string Status { get; set; } = "未注册";

    /// <summary>调用“切换浮窗”。</summary>
    public static void InvokeToggleFloating() => ToggleFloating?.Invoke();

    /// <summary>通知热键变更。</summary>
    public static void NotifyHotkeyChanged(string text) => HotkeyChanged?.Invoke(text);
}
