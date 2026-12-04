// ********************************************
//  ClassName：       HotkeyParser.cs
//  CreateTime：      2026-12-02  11:20
//  CreateAuthor：    DeepSeek
//  UpdateTime：      2026-12-02  11:24
//  UpdateAuthor：    DeepSeek
//  ********************************************

namespace StockLab.Core.Models;

/// <summary>解析后的全局热键（Win32 RegisterHotKey 用的修饰键 + 虚拟键）。</summary>
public readonly record struct HotkeySpec(uint Modifiers, uint VirtualKey, string Display);

/// <summary>
/// 把 "Ctrl+Alt+F" 这类文本解析成 Win32 热键。
/// 支持 Ctrl / Alt / Shift / Win 组合，主键为 A-Z、0-9、F1-F24。
/// </summary>
public static class HotkeyParser
{
    public const uint ModAlt = 0x0001;

    public const uint ModControl = 0x0002;

    public const uint ModShift = 0x0004;

    public const uint ModWin = 0x0008;

    /// <summary>解析热键文本。</summary>
    public static bool TryParse(string? text, out HotkeySpec spec, out string error)
    {
        spec = default;
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(text))
        {
            error = "热键为空";
            return false;
        }

        var modifiers = 0u;
        string? key = null;

        foreach (var raw in text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            switch (raw.ToLowerInvariant())
            {
                case "ctrl" or "control":
                    modifiers |= ModControl;
                    break;
                case "alt":
                    modifiers |= ModAlt;
                    break;
                case "shift":
                    modifiers |= ModShift;
                    break;
                case "win" or "windows" or "meta":
                    modifiers |= ModWin;
                    break;
                default:
                    if (key is not null)
                    {
                        error = "只能包含一个主键";
                        return false;
                    }

                    key = raw.ToUpperInvariant();
                    break;
            }
        }

        if (modifiers == 0)
        {
            error = "至少需要一个修饰键（Ctrl / Alt / Shift / Win）";
            return false;
        }

        if (key is null)
        {
            error = "缺少主键，例如 Ctrl+Alt+F";
            return false;
        }

        if (!HotkeyKeyMap.TryResolve(key, out var vk, out var needsShift))
        {
            error = "不支持的主键：只支持 A-Z、0-9、F1-F24、" + HotkeyKeyMap.SupportedSymbols + "、Space/Tab/Enter/方向键/小键盘";
            return false;
        }

        // ~ ! @ # 这类需要 Shift 的符号，自动补上 Shift 修饰键
        if (needsShift)
        {
            modifiers |= ModShift;
        }

        spec = new HotkeySpec(modifiers, vk, text.Trim());
        return true;
    }
}
